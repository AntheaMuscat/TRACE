using System.Collections.Generic;
using System.Linq;
using TMPro;
using Trace.Core;
using Trace.Gameplay;
using Trace.Interaction;
using Trace.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Trace.EditorTools
{
    /// <summary>
    /// Menu: TRACE > Build Crime Scene. Assembles the playable scene from the Blender layout:
    /// colliders, grab/select interactions, evidence, marker slots, XR rig, simulator,
    /// systems, mode panel and lighting. Safe to re-run; it rebuilds the scene from scratch.
    /// </summary>
    public static class TraceSceneBuilder
    {
        const string LayoutPath = "Assets/TRACE/Models/CrimeScene_Layout.fbx";
        const string ScenePath = "Assets/TRACE/Scenes/CrimeScene.unity";
        const string RigPath = "Assets/VRTemplateAssets/Prefabs/Setup/Complete XR Origin Set Up Variant.prefab";

        static Transform s_Root;

        [MenuItem("TRACE/Build Crime Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var layoutAsset = AssetDatabase.LoadAssetAtPath<GameObject>(LayoutPath);
            if (layoutAsset == null)
            {
                EditorUtility.DisplayDialog("TRACE", $"Could not find {LayoutPath}.", "OK");
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var layout = (GameObject)PrefabUtility.InstantiatePrefab(layoutAsset);
            PrefabUtility.UnpackPrefabInstance(layout, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            layout.name = "CrimeScene";
            s_Root = layout.transform;

            BuildStatic();
            BuildTools();
            BuildPPEAndStations();
            var evidence = BuildEvidence();
            BuildMarkerSlots(evidence);

            var spawn = Find("SPAWN_Player");
            var zone = Find("ZONE_SceneEntry");
            var zoneComp = zone.gameObject.AddComponent<SceneEntryZone>();
            zoneComp.returnPoint = spawn;

            BuildSystems();
            BuildRig(spawn, zone);
            BuildModePanel(spawn);
            BuildLighting();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings(ScenePath);
            Selection.activeGameObject = layout;

            EditorUtility.DisplayDialog("TRACE",
                "Crime scene built and saved to " + ScenePath + ".\n\nPress Play to test with the XR Interaction Simulator.", "OK");
        }

        // ---------- helpers ----------

        static Transform Find(string name)
        {
            var t = TraceUtil.FindChild(s_Root, name);
            if (t == null) Debug.LogWarning($"[TRACE] '{name}' not found in the layout.");
            return t;
        }

        static void StaticColliders(Transform t)
        {
            if (t == null) return;
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.name.StartsWith("EV_") || mf.name.StartsWith("ZONE_")) continue;
                if (mf.GetComponent<Collider>() == null) mf.gameObject.AddComponent<MeshCollider>();
                GameObjectUtility.SetStaticEditorFlags(mf.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI);
            }
        }

        /// <summary>Box collider on the root that fits every mesh underneath it.</summary>
        static BoxCollider FitBox(GameObject go)
        {
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            var box = go.AddComponent<BoxCollider>();
            bool first = true;
            var b = new Bounds();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3(
                        (i & 1) == 0 ? mb.min.x : mb.max.x,
                        (i & 2) == 0 ? mb.min.y : mb.max.y,
                        (i & 4) == 0 ? mb.min.z : mb.max.z);
                    var local = go.transform.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (first) { b = new Bounds(local, Vector3.zero); first = false; }
                    else b.Encapsulate(local);
                }
            }
            box.center = b.center;
            box.size = Vector3.Max(b.size, Vector3.one * 0.01f);
            return box;
        }

        static XRGrabInteractable Grab(Transform t, float mass = 0.3f)
        {
            if (t == null) return null;
            var go = t.gameObject;
            FitBox(go);
            if (!go.TryGetComponent(out Rigidbody rb)) rb = go.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            if (!go.TryGetComponent(out XRGrabInteractable g)) g = go.AddComponent<XRGrabInteractable>();
            g.useDynamicAttach = true;
            g.throwOnDetach = false;
            return g;
        }

        static XRSimpleInteractable Select(Transform t, bool fitBox = true)
        {
            if (t == null) return null;
            if (fitBox) FitBox(t.gameObject);
            if (!t.TryGetComponent(out XRSimpleInteractable s)) s = t.gameObject.AddComponent<XRSimpleInteractable>();
            return s;
        }

        static ProcedureActionTrigger Trigger(Transform t, ProcedureAction action, bool hide = false)
        {
            if (t == null) return null;
            var trig = t.gameObject.AddComponent<ProcedureActionTrigger>();
            trig.action = action;
            trig.hideOnSuccess = hide;
            return trig;
        }

        // ---------- build steps ----------

        static void BuildStatic()
        {
            string[] roots = { "Apartment_Floor", "Sofa", "Rug", "CoffeeTable", "Desk", "Chair", "Bookshelf", "CordonTape",
                               "PPEStation", "LogTable", "ToolTable", "PackTable", "WallSafe", "Window_Frame", "GloveBin",
                               "PowderJar", "LiftingTape_Roll", "PaperBag", "PlasticBag", "EvidenceBox" };
            foreach (var r in roots) StaticColliders(Find(r));

            // The wine glass stays where it is (it is the surface the print is on), but gets a collider.
            var glass = Find("WineGlass");
            if (glass != null && glass.GetComponent<Collider>() == null) glass.gameObject.AddComponent<MeshCollider>();
        }

        static void BuildTools()
        {
            Grab(Find("Camera_Body"), 0.6f).gameObject.AddComponent<ForensicCamera>();
            Grab(Find("ScaleRuler"), 0.05f).gameObject.AddComponent<ScaleRuler>();
            Grab(Find("ALSTorch_Body"), 0.4f).gameObject.AddComponent<ALSTorch>();
            Find("PowderJar").gameObject.AddComponent<PowderJar>();
            Grab(Find("FingerprintBrush_Handle"), 0.05f).gameObject.AddComponent<FingerprintBrush>();

            var tape = Grab(Find("LiftingTape_Strip"), 0.02f).gameObject;
            tape.AddComponent<EvidenceCarrier>();
            tape.AddComponent<LiftingTape>();

            var card = Grab(Find("BackingCard"), 0.02f).gameObject;
            card.AddComponent<EvidenceCarrier>();
            card.AddComponent<BackingCard>();

            var tw = Grab(Find("Tweezers"), 0.03f).gameObject;
            tw.AddComponent<EvidenceCarrier>();
            tw.AddComponent<Tweezers>();

            var swab = Grab(Find("Swab_Stick"), 0.01f).gameObject;
            swab.AddComponent<EvidenceCarrier>();
            swab.AddComponent<Swab>();

            Grab(Find("SwabTube"), 0.02f);
            Grab(Find("EvidenceSeal"), 0.01f);
            Grab(Find("Pen"), 0.01f);

            for (int i = 1; i <= 8; i++)
            {
                var m = Grab(Find($"EvidenceMarker_{i:00}"), 0.05f);
                if (m != null) m.gameObject.AddComponent<EvidenceMarker>().number = i;
            }

            // Packaging: finished packages are laid out on the floor beside the packaging table.
            var spawn = Find("SPAWN_Player");
            var packTable = Find("PackTable");
            var area = new GameObject("PackagedEvidenceArea").transform;
            area.SetParent(s_Root, true);
            Vector3 toSpawn = spawn.position - packTable.position; toSpawn.y = 0f;
            area.position = new Vector3(packTable.position.x, 0.02f, packTable.position.z) + toSpawn.normalized * 0.7f;
            area.rotation = Quaternion.LookRotation(-toSpawn.normalized);

            void Container(string name, PackagingType type)
            {
                var t = Find(name);
                if (t == null) return;
                var c = t.gameObject.AddComponent<PackagingContainer>();
                c.type = type;
                c.packagedArea = area;
            }
            Container("PaperBag", PackagingType.PaperBag);
            Container("PlasticBag", PackagingType.PlasticBag);
            Container("EvidenceBox", PackagingType.RigidBox);
        }

        static void BuildPPEAndStations()
        {
            var log = Find("EntryLog_Clipboard");
            Select(log); Trigger(log, ProcedureAction.SignEntryLog);

            var gloves = Find("GloveBox");
            Select(gloves); Trigger(gloves, ProcedureAction.PutOnGloves);

            var mask = Find("FaceMask");
            Select(mask); Trigger(mask, ProcedureAction.PutOnMask, true);

            // Group both overshoes so one selection puts on the pair.
            var l = Find("Overshoe_L"); var r = Find("Overshoe_R");
            var pair = new GameObject("Overshoes").transform;
            pair.SetParent(l.parent, true);
            pair.position = (l.position + r.position) * 0.5f;
            l.SetParent(pair, true); r.SetParent(pair, true);
            l.gameObject.AddComponent<BoxCollider>(); r.gameObject.AddComponent<BoxCollider>();
            pair.gameObject.AddComponent<XRSimpleInteractable>();
            Trigger(pair, ProcedureAction.PutOnOvershoes, true);

            var bin = Find("GloveBin");
            Select(bin, false); Trigger(bin, ProcedureAction.ChangeGloves);

            var tablet = Find("CaseTablet");
            Select(tablet); Trigger(tablet, ProcedureAction.SubmitCase);
            AddLabel(tablet, "SUBMIT CASE", 0.08f, 0.25f);
            AddLabel(bin, "CHANGE GLOVES", 0.62f, 0.4f);
            AddLabel(log, "SCENE ENTRY LOG\nselect to sign", 0.06f, 0.25f);
        }

        static List<EvidenceItem> BuildEvidence()
        {
            var list = new List<EvidenceItem>();
            EvidenceItem Ev(string obj, string id, string label, EvidenceType type, PackagingType pack,
                            bool als = false, bool docOnly = false, bool collectOnGrab = false)
            {
                var t = Find(obj);
                if (t == null) return null;
                foreach (var c in t.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                var e = t.gameObject.AddComponent<EvidenceItem>();
                e.Configure(id, label, type, pack, als, docOnly, collectOnGrab);
                if (als) t.gameObject.AddComponent<HiddenTrace>();
                t.gameObject.AddComponent<EvidenceDiscovery>();
                list.Add(e);
                return e;
            }

            var p1 = Ev("EV_Print_Glass", "E01", "fingerprint on the wine glass", EvidenceType.LatentPrint, PackagingType.PaperBag);
            p1.gameObject.AddComponent<LatentPrint>();
            var p2 = Ev("EV_Print_Safe", "E02", "fingerprint on the safe door", EvidenceType.LatentPrint, PackagingType.PaperBag);
            p2.gameObject.AddComponent<LatentPrint>();
            Ev("EV_Fibre", "E03", "fibre on the window latch", EvidenceType.Fibre, PackagingType.PaperBag);
            Ev("EV_BloodSmear", "E04", "blood smear on the window sill", EvidenceType.Biological, PackagingType.PaperBag, als: true);
            Ev("EV_ShoeMark", "E05", "muddy shoe mark", EvidenceType.Object, PackagingType.None, docOnly: true);

            var glove = Ev("EV_DroppedGlove", "E06", "dropped leather glove", EvidenceType.Object, PackagingType.PaperBag, collectOnGrab: true);
            Grab(glove.transform, 0.1f);
            var carrier = glove.gameObject.AddComponent<EvidenceCarrier>();
            carrier.item = glove;
            carrier.consumeOnPackage = true;
            return list;
        }

        static void BuildMarkerSlots(List<EvidenceItem> evidence)
        {
            foreach (var e in evidence)
            {
                var slot = Find("SLOT_" + e.name);
                if (slot == null) continue;
                var col = slot.gameObject.AddComponent<SphereCollider>();
                col.isTrigger = true;
                col.radius = 0.1f;
                col.center = new Vector3(0f, 0.04f, 0f);
                var socket = slot.gameObject.AddComponent<MarkerSocket>();
                socket.item = e;
            }
        }

        static void BuildSystems()
        {
            var sys = new GameObject("TRACE_Systems");
            sys.AddComponent<ProcedureLogger>();
            sys.AddComponent<PlayerPPE>();
            sys.AddComponent<ProcedureManager>();
            sys.AddComponent<FeedbackHUD>();
        }

        static void BuildRig(Transform spawn, Transform zone)
        {
            Vector3 look = zone.position - spawn.position; look.y = 0f;
            var rot = Quaternion.LookRotation(look.normalized);

            var rigAsset = AssetDatabase.LoadAssetAtPath<GameObject>(RigPath);
            if (rigAsset != null)
            {
                var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigAsset);
                rig.transform.SetPositionAndRotation(spawn.position, rot);
            }
            else Debug.LogError($"[TRACE] XR rig prefab not found at {RigPath}.");

            var sim = AssetDatabase.FindAssets("XR Interaction Simulator t:Prefab")
                .Select(g => AssetDatabase.GUIDToAssetPath(g))
                .FirstOrDefault(p => p.EndsWith("XR Interaction Simulator.prefab"));
            if (sim != null)
                PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(sim));
            else
                Debug.LogWarning("[TRACE] XR Interaction Simulator prefab not found. Import it from Package Manager > XR Interaction Toolkit > Samples > XR Device Simulator, or enable 'Use XR Interaction Simulator in scenes' in Project Settings > XR Plug-in Management > XR Interaction Toolkit.");
        }

        static void BuildModePanel(Transform spawn)
        {
            var anchor = Find("ANCHOR_ModePanel");
            var panel = new GameObject("ModePanel").transform;
            panel.position = anchor.position;
            Vector3 face = anchor.position - spawn.position; face.y = 0f;
            panel.rotation = Quaternion.LookRotation(face.normalized);

            var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = "Board";
            Object.DestroyImmediate(board.GetComponent<Collider>());
            board.transform.SetParent(panel, false);
            board.transform.localPosition = new Vector3(0f, 0f, 0.02f);
            board.transform.localScale = new Vector3(0.9f, 0.55f, 0.01f);
            board.GetComponent<Renderer>().sharedMaterial = MakeMat("TRACE_PanelDark", new Color(0.05f, 0.06f, 0.09f));

            Label(panel, "TRACE\n<size=60%>Every Contact Leaves a Trace\nCase #001 - The Midnight Heist</size>", new Vector3(0f, 0.15f, 0f), 1.1f, 0.85f);

            void Button(string text, SimulationMode mode, float x, Color color)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                b.name = $"{mode} Button";
                b.transform.SetParent(panel, false);
                b.transform.localPosition = new Vector3(x, -0.12f, 0f);
                b.transform.localScale = new Vector3(0.36f, 0.12f, 0.03f);
                b.GetComponent<Renderer>().sharedMaterial = MakeMat($"TRACE_{mode}Button", color);
                b.AddComponent<XRSimpleInteractable>();
                var mb = b.AddComponent<ModeButton>();
                mb.mode = mode;
                mb.panel = panel.gameObject;
                Label(panel, text, new Vector3(x, -0.12f, -0.02f), 0.55f, 0.34f);
            }
            Button("TRAINING\n<size=60%>guided, hints on</size>", SimulationMode.Training, -0.21f, new Color(0.1f, 0.4f, 0.25f));
            Button("ASSESSMENT\n<size=60%>no hints, graded</size>", SimulationMode.Assessment, 0.21f, new Color(0.45f, 0.15f, 0.12f));
        }

        static void Label(Transform parent, string text, Vector3 localPos, float size, float width)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.rectTransform.sizeDelta = new Vector2(width, 0.3f);
        }

        static void AddLabel(Transform target, string text, float height, float width)
        {
            if (target == null) return;
            var b = TraceUtil.WorldBounds(target);
            var go = new GameObject("Label");
            go.transform.SetParent(target, true);
            go.transform.position = new Vector3(b.center.x, b.max.y + height, b.center.z);
            var spawn = Find("SPAWN_Player");
            Vector3 face = go.transform.position - spawn.position; face.y = 0f;
            go.transform.rotation = Quaternion.LookRotation(face.normalized);
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.text = text;
            tmp.fontSize = 0.35f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(1f, 0.9f, 0.4f);
            tmp.rectTransform.sizeDelta = new Vector2(width, 0.15f);
        }

        static Material MakeMat(string name, Color color)
        {
            string path = $"Assets/TRACE/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static void BuildLighting()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.22f, 0.22f, 0.27f);

            var sun = new GameObject("Moonlight").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 0.25f;
            sun.color = new Color(0.6f, 0.7f, 1f);
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            void Lamp(string near, Color color, float intensity)
            {
                var t = Find(near);
                if (t == null) return;
                var b = TraceUtil.WorldBounds(t);
                var l = new GameObject($"Lamp ({near})").AddComponent<Light>();
                l.type = LightType.Point;
                l.color = color;
                l.intensity = intensity;
                l.range = 6f;
                l.shadows = LightShadows.Soft;
                l.transform.position = new Vector3(b.center.x, 2.35f, b.center.z);
            }
            Lamp("CoffeeTable", new Color(1f, 0.82f, 0.62f), 2.2f);
            Lamp("Desk", new Color(1f, 0.86f, 0.7f), 1.8f);
            Lamp("PPEStation", new Color(0.9f, 0.95f, 1f), 2.0f);
            Lamp("ToolTable", new Color(0.9f, 0.95f, 1f), 1.6f);
        }

        static void AddToBuildSettings(string path)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == path)) return;
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
