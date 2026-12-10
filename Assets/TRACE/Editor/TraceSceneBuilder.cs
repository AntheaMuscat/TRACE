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
using UnityEngine.Rendering.Universal;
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

            // Stop early, with a clear message, if the Blender export is missing a marker the build needs.
            var missing = new[] { "SPAWN_Player", "ZONE_SceneEntry", "ANCHOR_ModePanel", "Apartment_Floor" }
                .Where(n => TraceUtil.FindChild(s_Root, n) == null).ToList();
            if (missing.Count > 0)
            {
                EditorUtility.DisplayDialog("TRACE",
                    "The layout FBX is missing: " + string.Join(", ", missing) +
                    ".\n\nRe-export CrimeScene_Layout.fbx from Blender (hidden objects must be unhidden first).", "OK");
                return;
            }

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
            BuildSafetyFloor(spawn);
            BuildRig(spawn, zone);
            BuildModePanel(spawn);
            BuildMaterials();
            BuildLighting();
            BuildReflectionProbes();
            BuildPostProcessing();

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
            foreach (Transform child in s_Root)
                if (child.name.StartsWith("Decor_")) StaticColliders(child);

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

        // A flat, invisible box collider under the whole layout so the player can never fall through
        // a thin or flipped floor mesh. Its top sits exactly at the spawn height (the floor surface).
        static void BuildSafetyFloor(Transform spawn)
        {
            var b = TraceUtil.WorldBounds(s_Root);
            float top = spawn.position.y;
            var go = new GameObject("TRACE_SafetyFloor");
            go.transform.SetParent(s_Root, true);
            go.transform.position = new Vector3(b.center.x, top - 0.5f, b.center.z);
            go.transform.rotation = Quaternion.identity;
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(b.size.x + 4f, 1f, b.size.z + 4f);
            go.isStatic = true;
        }

        static void BuildRig(Transform spawn, Transform zone)
        {
            Vector3 look = zone.position - spawn.position; look.y = 0f;
            var rot = Quaternion.LookRotation(look.normalized);

            var rigAsset = AssetDatabase.LoadAssetAtPath<GameObject>(RigPath);
            if (rigAsset != null)
            {
                var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigAsset);
                rig.transform.SetPositionAndRotation(spawn.position + Vector3.up * 0.02f, rot);
                var guard = rig.AddComponent<FallGuard>();
                guard.respawnPoint = spawn;
            }
            else Debug.LogError($"[TRACE] XR rig prefab not found at {RigPath}.");

            // The XR Interaction Simulator is not placed in the scene. It is spawned automatically in the
            // Editor by Project Settings > XR Plug-in Management > XR Interaction Toolkit
            // ("Use XR Interaction Simulator in scenes"), so it never ends up in a headset build.
        }

        static void BuildModePanel(Transform spawn)
        {
            // Keep the panel in the direction of the Blender anchor, but at a comfortable reading
            // distance and eye height so the whole board fits in view (on a headset and on a monitor).
            var anchor = Find("ANCHOR_ModePanel");
            Vector3 dir = anchor.position - spawn.position; dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = spawn.forward;
            dir.Normalize();

            var panel = new GameObject("ModePanel").transform;
            panel.position = spawn.position + dir * 1.8f + Vector3.up * 1.45f;
            panel.rotation = Quaternion.LookRotation(dir);

            var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = "Board";
            Object.DestroyImmediate(board.GetComponent<Collider>());
            board.transform.SetParent(panel, false);
            board.transform.localPosition = new Vector3(0f, 0f, 0.02f);
            board.transform.localScale = new Vector3(1.3f, 0.8f, 0.01f);
            board.GetComponent<Renderer>().sharedMaterial = MakeUnlit("TRACE_PanelBoard", new Color(0.04f, 0.05f, 0.08f));

            var trim = GameObject.CreatePrimitive(PrimitiveType.Cube);
            trim.name = "Trim";
            Object.DestroyImmediate(trim.GetComponent<Collider>());
            trim.transform.SetParent(panel, false);
            trim.transform.localPosition = new Vector3(0f, 0.04f, 0.01f);
            trim.transform.localScale = new Vector3(1.1f, 0.004f, 0.005f);
            trim.GetComponent<Renderer>().sharedMaterial = MakeUnlit("TRACE_PanelTrim", new Color(1f, 0.8f, 0.2f));

            Label(panel, "TRACE", new Vector3(0f, 0.28f, 0f), 1.2f, 1.2f, 0.18f, new Color(1f, 0.85f, 0.3f));
            Label(panel, "Every Contact Leaves a Trace\n<size=80%>Case #001 \u2013 The Midnight Heist</size>",
                  new Vector3(0f, 0.13f, 0f), 0.45f, 1.2f, 0.14f, Color.white);

            void Button(string title, string sub, SessionMode mode, float x, Color color)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                b.name = $"{mode} Button";
                b.transform.SetParent(panel, false);
                b.transform.localPosition = new Vector3(x, -0.17f, 0f);
                b.transform.localScale = new Vector3(0.52f, 0.22f, 0.03f);
                b.GetComponent<Renderer>().sharedMaterial = MakeUnlit($"TRACE_{mode}ButtonFace", color);
                b.AddComponent<XRSimpleInteractable>();
                var mb = b.AddComponent<ModeButton>();
                mb.mode = mode;
                mb.panel = panel.gameObject;
                Label(panel, title, new Vector3(x, -0.135f, -0.02f), 0.5f, 0.48f, 0.08f, Color.white);
                Label(panel, sub, new Vector3(x, -0.215f, -0.02f), 0.3f, 0.48f, 0.06f, new Color(0.85f, 0.9f, 0.95f));
            }
            Button("TRAINING", "guided, hints on", SessionMode.Training, -0.3f, new Color(0.08f, 0.38f, 0.24f));
            Button("ASSESSMENT", "no hints, graded", SessionMode.Assessment, 0.3f, new Color(0.5f, 0.14f, 0.1f));

            Label(panel, "Point a controller at a button and press Select (grip)", new Vector3(0f, -0.34f, 0f),
                  0.25f, 1.2f, 0.05f, new Color(0.6f, 0.65f, 0.75f));
        }

        static void Label(Transform parent, string text, Vector3 localPos, float size, float width, float height, Color color)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMax = size;
            tmp.fontSizeMin = size * 0.3f;
            tmp.rectTransform.sizeDelta = new Vector2(width, height);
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

        // Unlit, so panel colours stay readable in the dark crime-scene lighting.
        static Material MakeUnlit(string name, Color color)
        {
            string path = $"Assets/TRACE/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(m);
            return m;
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

        // ---------- look: materials, lights, reflections, post-processing ----------

        /// <summary>Glowing lamp shades and proper see-through glass/plastic in URP.</summary>
        static void BuildMaterials()
        {
            var emissive = new Dictionary<string, (Color col, float hdr)>
            {
                { "TRACE_EmissiveWarm", (new Color(1f, 0.78f, 0.5f), 3f) },
                { "TRACE_EmissiveCool", (new Color(0.85f, 0.92f, 1f), 2.5f) },
                { "TRACE_EmissiveShade", (new Color(1f, 0.85f, 0.65f), 1.2f) },
                { "TRACE_EmissiveRed", (new Color(1f, 0.1f, 0.08f), 4f) },
                { "TRACE_EmissiveBlue", (new Color(0.15f, 0.3f, 1f), 4f) },
                { "TRACE_TabletScreen", (new Color(0.2f, 0.5f, 0.9f), 1.5f) },
                { "TRACE_ALSLens", (new Color(0.3f, 0.45f, 1f), 1.5f) },
            };
            var transparent = new Dictionary<string, Color>
            {
                { "TRACE_Glass", new Color(0.85f, 0.92f, 1f, 0.18f) },
                { "TRACE_DisplayGlass", new Color(0.85f, 0.92f, 1f, 0.12f) },
                { "TRACE_PlasticBag", new Color(0.9f, 0.92f, 0.95f, 0.35f) },
                { "TRACE_LiftTape", new Color(0.9f, 0.95f, 1f, 0.45f) },
                { "TRACE_TubeClear", new Color(0.9f, 0.95f, 1f, 0.35f) },
            };

            var cache = new Dictionary<string, Material>();
            foreach (var r in s_Root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string n = mats[i].name.Replace(" (Instance)", "");
                    if (!cache.TryGetValue(n, out var replacement))
                    {
                        replacement = null;
                        if (emissive.TryGetValue(n, out var e)) replacement = EmissiveMat(n, e.col, e.hdr, mats[i]);
                        else if (transparent.TryGetValue(n, out var c)) replacement = TransparentMat(n, c);
                        cache[n] = replacement;
                    }
                    if (replacement != null) { mats[i] = replacement; changed = true; }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        static Material EmissiveMat(string name, Color color, float hdr, Material source)
        {
            string path = $"Assets/TRACE/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", color * hdr);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material TransparentMat(string name, Color color)
        {
            string path = $"Assets/TRACE/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_Smoothness", 0.95f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// Lights come from LIGHT_* markers placed in Blender, e.g. LIGHT_Point_Warm_Living,
        /// LIGHT_Spot_Moon (aimed at LIGHTTARGET_Moon), LIGHT_Police_Red.
        /// </summary>
        static void BuildLighting()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.24f, 0.26f, 0.32f);
            RenderSettings.ambientEquatorColor = new Color(0.17f, 0.17f, 0.2f);
            RenderSettings.ambientGroundColor = new Color(0.09f, 0.08f, 0.07f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.05f, 0.06f, 0.09f);
            RenderSettings.fogDensity = 0.018f;

            var sun = new GameObject("Night Sky Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 0.3f;
            sun.color = new Color(0.45f, 0.55f, 0.9f);
            sun.shadows = LightShadows.None;
            sun.transform.rotation = Quaternion.Euler(45f, -30f, 0f);

            var markers = s_Root.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("LIGHT_")).ToList();
            if (markers.Count == 0)
            {
                Debug.LogWarning("[TRACE] No LIGHT_ markers in the layout; using fallback lamps.");
                FallbackLamps();
                return;
            }

            var parent = new GameObject("Lights").transform;
            Light red = null, blue = null;
            foreach (var m in markers)
            {
                var parts = m.name.Split('_');            // LIGHT, Type, Preset, [id]
                string type = parts.Length > 1 ? parts[1] : "Point";
                string preset = parts.Length > 2 ? parts[2] : "Warm";
                var l = new GameObject(m.name.Replace("LIGHT_", "Light ")).AddComponent<Light>();
                l.transform.SetParent(parent, true);
                l.transform.position = m.position;
                l.shadows = LightShadows.None;

                switch (preset)
                {
                    case "Warm": Set(l, LightType.Point, new Color(1f, 0.76f, 0.52f), 2.6f, 5.5f); l.shadows = LightShadows.Soft; break;
                    case "Lamp": Set(l, LightType.Point, new Color(1f, 0.68f, 0.4f), 1.4f, 3.2f); break;
                    case "Cool": Set(l, LightType.Point, new Color(0.82f, 0.9f, 1f), 1.6f, 4.5f); break;
                    case "Moon": Set(l, LightType.Spot, new Color(0.45f, 0.58f, 1f), 7f, 9f, 55f); l.shadows = LightShadows.Soft; break;
                    case "Display": Set(l, LightType.Spot, new Color(1f, 0.96f, 0.88f), 9f, 4f, 28f); l.shadows = LightShadows.Soft; break;
                    case "Desk": Set(l, LightType.Spot, new Color(1f, 0.78f, 0.48f), 3f, 2.5f, 75f); break;
                    case "Picture": Set(l, LightType.Spot, new Color(1f, 0.85f, 0.65f), 2.5f, 2f, 60f); break;
                    case "Red": Set(l, LightType.Point, new Color(1f, 0.08f, 0.06f), 3f, 6f); red = l; break;
                    case "Blue": Set(l, LightType.Point, new Color(0.12f, 0.3f, 1f), 3f, 6f); blue = l; break;
                    default: Set(l, LightType.Point, Color.white, 1.5f, 4f); break;
                }
                if (type == "Spot")
                {
                    string key = string.Join("_", parts.Skip(2));
                    var target = TraceUtil.FindChild(s_Root, "LIGHTTARGET_" + key);
                    l.transform.rotation = target != null
                        ? Quaternion.LookRotation(target.position - m.position)
                        : Quaternion.LookRotation(Vector3.down);
                }
            }
            if (red != null || blue != null)
            {
                var f = parent.gameObject.AddComponent<PoliceLightFlasher>();
                f.red = red; f.blue = blue;
            }
        }

        static void Set(Light l, LightType type, Color color, float intensity, float range, float spot = 60f)
        {
            l.type = type;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            if (type == LightType.Spot) { l.spotAngle = spot; l.innerSpotAngle = spot * 0.6f; }
        }

        static void FallbackLamps()
        {
            void Lamp(string near, Color color, float intensity)
            {
                var t = Find(near);
                if (t == null) return;
                var b = TraceUtil.WorldBounds(t);
                var l = new GameObject($"Lamp ({near})").AddComponent<Light>();
                Set(l, LightType.Point, color, intensity, 6f);
                l.transform.position = new Vector3(b.center.x, 2.35f, b.center.z);
            }
            Lamp("CoffeeTable", new Color(1f, 0.82f, 0.62f), 2.2f);
            Lamp("Desk", new Color(1f, 0.86f, 0.7f), 1.8f);
            Lamp("PPEStation", new Color(0.9f, 0.95f, 1f), 2.0f);
        }

        /// <summary>One reflection probe per room so marble, glass and metal pick up their surroundings.</summary>
        static void BuildReflectionProbes()
        {
            void Probe(string near, Vector3 size)
            {
                var t = Find(near);
                if (t == null) return;
                var b = TraceUtil.WorldBounds(t);
                var p = new GameObject($"Reflection Probe ({near})").AddComponent<ReflectionProbe>();
                p.transform.position = new Vector3(b.center.x, 1.4f, b.center.z);
                p.mode = ReflectionProbeMode.Realtime;
                p.refreshMode = ReflectionProbeRefreshMode.OnAwake;
                p.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
                p.size = size;
                p.boxProjection = true;
                p.resolution = 128;
            }
            Probe("CoffeeTable", new Vector3(6f, 3f, 6f));
            Probe("Desk", new Vector3(4f, 3f, 6f));
            Probe("PPEStation", new Vector3(4f, 3f, 5f));
        }

        /// <summary>Global volume: filmic tonemapping, bloom on lamps, vignette and a cool night grade.</summary>
        static void BuildPostProcessing()
        {
            const string path = "Assets/TRACE/Materials/TRACE_PostFX.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            T Add<T>() where T : VolumeComponent
            {
                var c = profile.Add<T>(true);
                c.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(c, profile);
                return c;
            }
            var tone = Add<Tonemapping>(); tone.mode.Override(TonemappingMode.ACES);
            var bloom = Add<Bloom>(); bloom.threshold.Override(1.0f); bloom.intensity.Override(0.8f); bloom.scatter.Override(0.65f);
            var vig = Add<Vignette>(); vig.intensity.Override(0.25f); vig.smoothness.Override(0.45f);
            var col = Add<ColorAdjustments>(); col.postExposure.Override(0.6f); col.contrast.Override(18f); col.saturation.Override(-8f);
            col.colorFilter.Override(new Color(0.94f, 0.97f, 1f));
            var wb = Add<WhiteBalance>(); wb.temperature.Override(-8f);
            var grain = Add<FilmGrain>(); grain.intensity.Override(0.12f);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var go = new GameObject("Global Post Processing");
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;

            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.FastApproximateAntialiasing;
                cam.allowHDR = true;
            }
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
