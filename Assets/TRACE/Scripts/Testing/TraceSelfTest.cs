#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Trace.Core;
using Trace.Gameplay;
using Trace.UI;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Trace.Testing
{
    /// <summary>
    /// Automated play-through of the TRACE crime scene, started from TRACE > Run Automated Tests.
    /// Each scenario reloads the scene, then drives the real game objects (camera, markers, brush,
    /// tape, tweezers, swab, ALS torch, packaging) and the procedure rules, and checks the result.
    /// Results go to the Console and to TestResults/TRACE_SelfTest.txt in the project folder.
    /// Editor only: never included in a build.
    /// </summary>
    public class TraceSelfTest : MonoBehaviour
    {
        public const string FlagKey = "TRACE_SELFTEST_RUN";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (!UnityEditor.SessionState.GetBool(FlagKey, false)) return;
            UnityEditor.SessionState.SetBool(FlagKey, false);
            var go = new GameObject("TRACE Self Test");
            DontDestroyOnLoad(go);
            go.AddComponent<TraceSelfTest>();
        }

        class Result { public string scenario, check, detail; public bool pass; }

        readonly List<Result> m_Results = new List<Result>();
        readonly List<MistakeType> m_Mistakes = new List<MistakeType>();
        string m_Scenario;
        DateTime m_StartedAt;

        static ProcedureManager PM => ProcedureManager.Instance;
        MistakeType LastMistake => m_Mistakes.Count > 0 ? m_Mistakes[m_Mistakes.Count - 1] : MistakeType.None;

        void Check(bool pass, string check, string detail = "")
        {
            m_Results.Add(new Result { scenario = m_Scenario, check = check, pass = pass, detail = detail });
            Debug.Log($"[TRACE TEST] {(pass ? "PASS" : "FAIL")}  {m_Scenario} :: {check} {(pass ? "" : detail)}");
        }

        // ---------------------------------------------------------------- runner

        IEnumerator Start()
        {
            m_StartedAt = DateTime.Now;
            ProcedureLogger.PlayerLabel = "Automated test";   // keeps test runs separate in the analytics
            var scenarios = new List<(string, Func<IEnumerator>)>
            {
                ("1. Rules: full Training case", RulesFullCase),
                ("2. Rules: mistakes are blocked in Training", RulesMistakesTraining),
                ("3. Rules: mistakes are recorded in Assessment", RulesAssessment),
                ("4. Scene entry zone", EntryZone),
                ("5. Fingerprint chain with the real tools (E01)", FingerprintChain),
                ("6. Fibre, blood and glove with the real tools", OtherEvidence),
                ("7. Controls and grips", ControlsAndGrips),
            };

            foreach (var (name, fn) in scenarios)
            {
                m_Scenario = name;
                yield return Reload();
                if (PM == null) { Check(false, "Scene loads with a ProcedureManager"); continue; }

                var it = fn();
                while (true)
                {
                    object current;
                    try
                    {
                        if (!it.MoveNext()) break;
                        current = it.Current;
                    }
                    catch (Exception ex)
                    {
                        Check(false, "Runs without errors", $"{ex.GetType().Name}: {ex.Message}");
                        break;
                    }
                    yield return current;
                }
            }

            WriteReport();
            ProcedureLogger.PlayerLabel = "Player";
            UnityEditor.EditorApplication.isPlaying = false;
        }

        IEnumerator Reload()
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            yield return null;
            yield return null;
            yield return new WaitForSeconds(1.5f);   // let Start() methods and the controls setup run
            m_Mistakes.Clear();
            if (PM != null) PM.onMistake.AddListener((m, r) => m_Mistakes.Add(m));
            FreezeRig();
        }

        /// <summary>Stops gravity and the fall guard so the test can place the player's head freely.</summary>
        static void FreezeRig()
        {
            var origin = FindFirstObjectByType<XROrigin>();
            if (origin == null) return;
            foreach (var mb in origin.GetComponentsInChildren<MonoBehaviour>(true))
            {
                string n = mb.GetType().Name;
                if (n.Contains("Gravity") || n.Contains("BodyTransformer") || n == "FallGuard") mb.enabled = false;
            }
            var cc = origin.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
        }

        void WriteReport()
        {
            int pass = m_Results.Count(r => r.pass), fail = m_Results.Count - pass;
            var sb = new StringBuilder();
            sb.AppendLine("TRACE automated test run");
            sb.AppendLine($"Started: {m_StartedAt:yyyy-MM-dd HH:mm:ss}   Finished: {DateTime.Now:HH:mm:ss}");
            sb.AppendLine($"Result: {pass} passed, {fail} failed, {m_Results.Count} checks");
            foreach (var group in m_Results.GroupBy(r => r.scenario))
            {
                sb.AppendLine();
                sb.AppendLine(group.Key);
                foreach (var r in group)
                    sb.AppendLine($"  [{(r.pass ? "PASS" : "FAIL")}] {r.check}{(r.pass || string.IsNullOrEmpty(r.detail) ? "" : "  -> " + r.detail)}");
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "TestResults"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "TRACE_SelfTest.txt");
            File.WriteAllText(path, sb.ToString());
            File.Copy(path, Path.Combine(dir, $"TRACE_SelfTest_{DateTime.Now:yyyyMMdd_HHmmss}.txt"), true);

            string summary = $"[TRACE TEST] Finished: {pass} passed, {fail} failed. Report: {path}";
            if (fail == 0) Debug.Log(summary); else Debug.LogWarning(summary);
        }

        // ---------------------------------------------------------------- helpers

        static EvidenceItem Item(string id) => PM.Evidence.First(e => e.EvidenceId == id);
        static bool Do(ProcedureAction a, EvidenceItem i = null, PackagingType p = PackagingType.None) => PM.TryAction(a, i, p);

        void EnterScene(SessionMode mode)
        {
            PM.BeginSession(mode);
            Do(ProcedureAction.SignEntryLog);
            Do(ProcedureAction.PutOnGloves);
            Do(ProcedureAction.PutOnMask);
            Do(ProcedureAction.PutOnOvershoes);
        }

        static bool Document(EvidenceItem e) =>
            Do(ProcedureAction.DiscoverItem, e) && Do(ProcedureAction.PlaceMarker, e) &&
            Do(ProcedureAction.PhotographOverall, e) && Do(ProcedureAction.PhotographMidRange, e) &&
            Do(ProcedureAction.PhotographCloseUp, e);

        void ExpectBlocked(ProcedureAction a, EvidenceItem i, MistakeType expected, string check, PackagingType p = PackagingType.None)
        {
            int before = m_Mistakes.Count;
            bool result = Do(a, i, p);
            Check(!result && m_Mistakes.Count == before + 1 && LastMistake == expected, check,
                  $"action returned {result}, last mistake {LastMistake} (expected {expected})");
        }

        static string NewestSessionFile()
        {
            var dir = Application.persistentDataPath;
            if (!Directory.Exists(dir)) return null;
            return new DirectoryInfo(dir).GetFiles("trace_session_*.json")
                .OrderByDescending(f => f.LastWriteTime).Select(f => f.FullName).FirstOrDefault();
        }

        static void Hold(Component c)
        {
            var rb = c.GetComponent<Rigidbody>();
            if (rb != null) { rb.isKinematic = true; }
        }

        /// <summary>Moves an object so that a point on it (tip, centre, lens) lands on a target.</summary>
        static void MovePointTo(Component c, Func<Vector3> point, Vector3 target)
        {
            Hold(c);
            c.transform.position += target - point();
            Physics.SyncTransforms();
        }

        static Vector3 PrivateVector(Component c, string property)
        {
            var p = c.GetType().GetProperty(property, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return p != null ? (Vector3)p.GetValue(c) : c.transform.position;
        }

        static T PrivateField<T>(object o, string field) where T : class
        {
            var f = o.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            return f != null ? f.GetValue(o) as T : null;
        }

        /// <summary>Horizontal direction from a point towards the player's spawn, used to stand "in front" of an item.</summary>
        static Vector3 TowardsSpawn(Vector3 from)
        {
            var spawn = GameObject.Find("SPAWN_Player");
            Vector3 d = (spawn != null ? spawn.transform.position : Vector3.zero) - from;
            d.y = 0f;
            return d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.back;
        }

        /// <summary>Puts the player's head at a position, looking at a point, by moving the XR Origin.</summary>
        static void PlaceHead(Vector3 position, Vector3 lookAt)
        {
            var origin = FindFirstObjectByType<XROrigin>();
            var cam = origin.Camera.transform;
            Quaternion rel = Quaternion.Inverse(origin.transform.rotation) * cam.rotation;
            Vector3 relPos = origin.transform.InverseTransformPoint(cam.position);
            Quaternion want = Quaternion.LookRotation(lookAt - position, Vector3.up);
            Quaternion originRot = want * Quaternion.Inverse(rel);
            origin.transform.SetPositionAndRotation(position - originRot * relPos, originRot);
        }

        /// <summary>Points a tool's working transform (lens or beam) at a target from a given distance.</summary>
        static void Aim(Component tool, Transform working, Vector3 target, float distance, Vector3 awayDir)
        {
            Hold(tool);
            Vector3 from = target + awayDir * distance;
            Quaternion localRot = Quaternion.Inverse(tool.transform.rotation) * working.rotation;
            tool.transform.rotation = Quaternion.LookRotation(target - from, Vector3.up) * Quaternion.Inverse(localRot);
            tool.transform.position += from - working.position;
            Physics.SyncTransforms();
        }

        static void Activate(Component tool)
        {
            var grab = tool.GetComponent<XRGrabInteractable>();
            grab.activated.Invoke(new ActivateEventArgs());
        }

        static Vector3 BagCenter(PackagingType type)
        {
            var c = FindObjectsByType<PackagingContainer>(FindObjectsSortMode.None).First(p => p.type == type);
            return TraceUtil.WorldBounds(c.transform).center;
        }

        static XRBaseInputInteractor AnyHandInteractor() =>
            FindObjectsByType<XRBaseInputInteractor>(FindObjectsSortMode.None)
                .OrderByDescending(i => i is NearFarInteractor).FirstOrDefault();

        static void Select(XRBaseInteractable interactable)
        {
            var interactor = AnyHandInteractor();
            interactable.interactionManager.SelectEnter((IXRSelectInteractor)interactor, (IXRSelectInteractable)interactable);
        }

        // ---------------------------------------------------------------- 1. rules: full case

        IEnumerator RulesFullCase()
        {
            PM.BeginSession(SessionMode.Training);
            Check(Do(ProcedureAction.SignEntryLog) && PM.LogSigned, "Sign the scene entry log");
            Do(ProcedureAction.PutOnGloves); Do(ProcedureAction.PutOnMask); Do(ProcedureAction.PutOnOvershoes);
            Check(PM.PPE != null && PM.PPE.FullyEquipped, "Gloves, mask and overshoes on");
            Check(PM.Evidence.Count == 6, "Six evidence items in the scene", $"found {PM.Evidence.Count}");

            foreach (var e in PM.Evidence)
            {
                bool ok = Document(e);
                if (e.Type == EvidenceType.LatentPrint)
                    ok &= Do(ProcedureAction.DevelopPrint, e) && Do(ProcedureAction.PhotographDevelopedPrint, e) && Do(ProcedureAction.LiftPrint, e);
                else if (!e.DocumentOnly)
                    ok &= Do(ProcedureAction.CollectItem, e);
                if (!e.DocumentOnly)
                    ok &= Do(ProcedureAction.PackageItem, e, e.CorrectPackaging) && Do(ProcedureAction.SealPackage, e);
                ok &= Do(ProcedureAction.ChangeGloves);
                Check(ok && e.Complete, $"{e.EvidenceId} {e.DisplayName}: every step accepted",
                      $"last mistake {LastMistake}");
            }

            Check(PM.AllComplete(), "All evidence complete");
            Check(Do(ProcedureAction.SubmitCase) && PM.Submitted, "Submit the case");
            Check(m_Mistakes.Count == 0, "No mistakes recorded", string.Join(", ", m_Mistakes));
            string report = PerformanceReport.Build(PM);
            Check(report.Contains("Grade A"), "Performance report shows grade A");
            Check(report.Contains("6 / 6"), "Report shows 6 / 6 evidence recovered");
            yield return null;

            var file = NewestSessionFile();
            bool fresh = file != null && (DateTime.Now - File.GetLastWriteTime(file)).TotalSeconds < 60;
            Check(fresh, "Session file saved after submitting", file ?? "no file");
            if (fresh)
            {
                string json = File.ReadAllText(file);
                Check(json.Contains("SubmitCase") && json.Contains("E06"), "Session file lists the actions and evidence");
                var saved = JsonUtility.FromJson<ProcedureSession>(json);
                Check(saved.submitted && saved.grade == "A" && saved.evidence.Count == 6 && saved.player == "Automated test",
                      "Session file includes the outcome summary (player, grade, evidence)", $"submitted {saved.submitted}, grade {saved.grade}, {saved.evidence.Count} items, player {saved.player}");
            }
        }

        // ---------------------------------------------------------------- 2. rules: Training mistakes

        IEnumerator RulesMistakesTraining()
        {
            PM.BeginSession(SessionMode.Training);
            var glass = Item("E01"); var safe = Item("E02"); var glove = Item("E06");

            ExpectBlocked(ProcedureAction.PutOnGloves, null, MistakeType.EnteredWithoutSigningLog, "PPE before signing the log is blocked");
            Check(!PM.PPE.HasGloves, "Gloves are not put on");

            Do(ProcedureAction.SignEntryLog);
            ExpectBlocked(ProcedureAction.DiscoverItem, glass, MistakeType.TouchedWithoutGloves, "Searching without PPE is blocked");
            Do(ProcedureAction.PutOnGloves); Do(ProcedureAction.PutOnMask); Do(ProcedureAction.PutOnOvershoes);

            Do(ProcedureAction.DiscoverItem, glass);
            ExpectBlocked(ProcedureAction.PhotographOverall, glass, MistakeType.StepOutOfOrder, "Photo before placing a marker is blocked");
            Do(ProcedureAction.PlaceMarker, glass);
            Do(ProcedureAction.PhotographOverall, glass);
            ExpectBlocked(ProcedureAction.PhotographCloseUp, glass, MistakeType.CloseUpWithoutPriorPhotos, "Close-up before mid-range is blocked");
            ExpectBlocked(ProcedureAction.DevelopPrint, glass, MistakeType.StepOutOfOrder, "Powdering before all photos is blocked");
            Do(ProcedureAction.PhotographMidRange, glass);
            Do(ProcedureAction.PhotographCloseUp, glass);
            Do(ProcedureAction.DevelopPrint, glass);
            ExpectBlocked(ProcedureAction.LiftPrint, glass, MistakeType.LiftedBeforePhotographing, "Lifting before photographing the developed print is blocked");

            Do(ProcedureAction.DiscoverItem, glove);
            ExpectBlocked(ProcedureAction.CollectItem, glove, MistakeType.MovedBeforePhotographing, "Collecting before marking and photographing is blocked");

            Do(ProcedureAction.PhotographDevelopedPrint, glass);
            Do(ProcedureAction.LiftPrint, glass);   // gloves have now handled E01
            Do(ProcedureAction.PlaceMarker, glove); Do(ProcedureAction.PhotographOverall, glove);
            Do(ProcedureAction.PhotographMidRange, glove); Do(ProcedureAction.PhotographCloseUp, glove);
            ExpectBlocked(ProcedureAction.CollectItem, glove, MistakeType.CrossContamination, "Handling a new item without changing gloves is blocked");

            Do(ProcedureAction.ChangeGloves);
            Check(Do(ProcedureAction.CollectItem, glove), "Collecting works after changing gloves");
            ExpectBlocked(ProcedureAction.PackageItem, glove, MistakeType.WrongPackaging, "Wrong packaging (plastic bag) is blocked", PackagingType.PlasticBag);
            ExpectBlocked(ProcedureAction.SealPackage, glove, MistakeType.StepOutOfOrder, "Sealing before packaging is blocked");
            ExpectBlocked(ProcedureAction.SubmitCase, null, MistakeType.SubmittedIncomplete, "Submitting an incomplete case is blocked");
            Check(!PM.Submitted, "Case stays open");

            // Over-powdering the safe print with the real print component.
            Document(safe);
            var lp = LatentPrint.All.First(p => p.Item == safe);
            for (int i = 0; i < 40; i++) lp.Brush(0.1f);
            Check(safe.PrintDeveloped, "Brushing develops the safe print");
            Check(m_Mistakes.Contains(MistakeType.OverPowdered), "Brushing on after it is developed is flagged as over-powdering");
            Check(safe.PrintQuality < 1f, "Over-powdering lowers print quality", $"quality {safe.PrintQuality}");
            yield return null;
        }

        // ---------------------------------------------------------------- 3. rules: Assessment

        IEnumerator RulesAssessment()
        {
            PM.BeginSession(SessionMode.Assessment);
            var glove = Item("E06");

            Check(Do(ProcedureAction.PutOnGloves) && PM.PPE.HasGloves, "PPE before the log is allowed in Assessment");
            Check(LastMistake == MistakeType.EnteredWithoutSigningLog, "...but recorded as a mistake");
            Do(ProcedureAction.SignEntryLog); Do(ProcedureAction.PutOnMask); Do(ProcedureAction.PutOnOvershoes);

            Document(glove);
            Do(ProcedureAction.CollectItem, glove);
            Check(Do(ProcedureAction.PackageItem, glove, PackagingType.PlasticBag), "Wrong packaging is allowed in Assessment");
            Check(LastMistake == MistakeType.WrongPackaging && glove.IntegrityCompromised, "...recorded, and the item's integrity is marked compromised");

            Check(Do(ProcedureAction.SubmitCase) && PM.Submitted, "Incomplete case can be submitted in Assessment");
            Check(m_Mistakes.Count == 3, "Exactly 3 mistakes recorded", string.Join(", ", m_Mistakes));
            string report = PerformanceReport.Build(PM);
            Check(report.Contains("3 mistakes"), "Report lists the 3 mistakes");
            Check(!report.Contains("Grade A"), "Report grade is below A");
            yield return null;

            var file = NewestSessionFile();
            Check(file != null && File.ReadAllText(file).Contains("WrongPackaging"), "Session file records the mistakes", file ?? "no file");
        }

        // ---------------------------------------------------------------- 4. entry zone

        IEnumerator EntryZone()
        {
            PM.BeginSession(SessionMode.Training);
            var zone = FindFirstObjectByType<SceneEntryZone>();
            Check(zone != null, "Scene entry zone exists");
            if (zone == null) yield break;

            Vector3 inside = zone.transform.position;
            PlaceHead(inside, inside + Vector3.forward);
            yield return new WaitForSeconds(0.5f);
            Check(m_Mistakes.Contains(MistakeType.EnteredWithoutSigningLog), "Walking in before signing the log is flagged");
            float dist = Vector3.Distance(Camera.main.transform.position, inside);
            Check(dist > 0.8f, "Player is sent back to the hallway", $"{dist:0.00} m from the doorway");

            yield return new WaitForSeconds(2.2f);  // zone cooldown
            m_Mistakes.Clear();
            Do(ProcedureAction.SignEntryLog); Do(ProcedureAction.PutOnGloves); Do(ProcedureAction.PutOnMask); Do(ProcedureAction.PutOnOvershoes);
            PlaceHead(inside, inside + Vector3.forward);
            yield return new WaitForSeconds(0.5f);
            Check(m_Mistakes.Count == 0, "With log signed and PPE on, walking in is allowed");
        }

        // ---------------------------------------------------------------- 5. fingerprint chain (real tools)

        IEnumerator FingerprintChain()
        {
            EnterScene(SessionMode.Training);
            var glass = Item("E01");
            Vector3 away = TowardsSpawn(glass.Center);

            // Find by looking at it.
            PlaceHead(glass.Center + away * 1.4f + Vector3.up * 0.6f, glass.Center);
            yield return new WaitForSeconds(1.5f);
            Check(glass.Discovered, "Looking at the wine glass for a second finds it");

            // Marker drop spot and snapping.
            var socket = FindObjectsByType<MarkerSocket>(FindObjectsSortMode.None).FirstOrDefault(s => s.item == glass);
            Check(socket != null, "Wine glass has a marker spot");
            if (socket == null) yield break;
            var ring = socket.transform.Find("Marker Drop Spot");
            Check(ring != null && ring.gameObject.activeInHierarchy, "Yellow drop spot shows once the glass is found");

            var marker = FindObjectsByType<EvidenceMarker>(FindObjectsSortMode.None).OrderBy(m => m.number).First();
            Hold(marker);
            marker.transform.position = socket.transform.position + Vector3.up * 0.06f;
            var mrb = marker.GetComponent<Rigidbody>();
            if (mrb != null) mrb.isKinematic = false;
            Physics.SyncTransforms();
            yield return new WaitForSeconds(1.5f);
            Check(glass.Marked, "Marker released on the spot snaps in and counts", $"marker {marker.number}");
            Check(ring == null || !ring.gameObject.activeInHierarchy, "Drop spot hides once marked");

            // Photos with the real camera.
            var cam = FindFirstObjectByType<ForensicCamera>();
            var lens = cam.transform.Find("Lens Point");
            Check(lens != null, "Camera has a lens point");
            var ruler = FindFirstObjectByType<ScaleRuler>();
            MovePointTo(ruler, () => ruler.transform.position, glass.Center + away * 3f + Vector3.down * 0.5f); // keep it out of the way

            Aim(cam, lens, glass.Center, 2.2f, (away + Vector3.up * 0.3f).normalized);
            cam.TakePhoto(); yield return null;
            Check(glass.PhotoOverall, "Camera at 2.2 m takes the overall photo");

            Aim(cam, lens, glass.Center, 1.0f, (away + Vector3.up * 0.3f).normalized);
            cam.TakePhoto(); yield return null;
            Check(glass.PhotoMidRange, "Camera at 1.0 m takes the mid-range photo");

            Aim(cam, lens, glass.Center, 0.4f, (away + Vector3.up * 0.3f).normalized);
            cam.TakePhoto(); yield return null;
            Check(!glass.PhotoCloseUp && LastMistake == MistakeType.NoScaleInPhoto, "Close-up without the ruler is flagged");

            var rulerRing = PrivateField<Transform>(socket, "m_RulerRing");
            Check(rulerRing != null && rulerRing.gameObject.activeInHierarchy, "Cyan ruler spot shows when the close-up is due");
            if (rulerRing != null)
            {
                MovePointTo(ruler, () => ruler.GetComponent<Renderer>().bounds.center, rulerRing.position + Vector3.up * 0.01f);
                yield return null;
                Check(!rulerRing.gameObject.activeInHierarchy, "Ruler spot hides once the ruler is on it");
            }
            cam.TakePhoto(); yield return null;
            Check(glass.PhotoCloseUp, "Close-up with the ruler on the spot is accepted");
            var photoEvents = PM.EventLog.Events.Where(e => e.action.StartsWith("Photograph") && e.correct).ToList();
            Check(photoEvents.Count >= 3 && photoEvents.All(e => e.value > 0f), "Each photo logs the camera distance for the analytics",
                  string.Join(", ", photoEvents.Select(e => $"{e.action} {e.value:0.00} m")));

            // Powder brush.
            var brush = FindFirstObjectByType<FingerprintBrush>();
            var jar = PowderJar.All.FirstOrDefault();
            Check(jar != null, "Powder jar exists");
            if (jar == null) yield break;
            MovePointTo(brush, () => PrivateVector(brush, "Tip"), jar.Mouth);
            yield return null; yield return null;
            Check(brush.Powder > 0.9f, "Touching the brush to the jar loads powder", $"powder {brush.Powder:0.00}");

            var lp = LatentPrint.All.First(p => p.Item == glass);
            float t = 0f;
            while (!glass.PrintDeveloped && t < 5f)
            {
                Vector3 sweep = lp.Center + new Vector3(Mathf.Sin(t * 20f) * 0.02f, 0f, 0f);
                MovePointTo(brush, () => PrivateVector(brush, "Tip"), sweep);
                t += Time.deltaTime;
                yield return null;
            }
            MovePointTo(brush, () => PrivateVector(brush, "Tip"), lp.Center + Vector3.up * 0.5f);
            Check(glass.PrintDeveloped && lp.IsDeveloped, "Sweeping the loaded brush over the print develops it", $"after {t:0.0} s");
            Check(!m_Mistakes.Contains(MistakeType.OverPowdered), "Stopping once developed avoids over-powdering");

            cam.TakePhoto(); yield return null;
            Check(glass.DevelopedPrintPhotographed, "Close-up of the developed print is taken");

            // Lift, backing card, packaging, sealing.
            var tape = FindFirstObjectByType<LiftingTape>();
            MovePointTo(tape, () => tape.Center, lp.Center);
            Activate(tape); yield return null;
            Check(tape.HeldPrint == glass && glass.Collected, "Tape held on the print and triggered lifts it");

            var card = FindFirstObjectByType<BackingCard>();
            var cardCarrier = card.GetComponent<EvidenceCarrier>();
            Hold(card);
            MovePointTo(tape, () => tape.Center, cardCarrier.Center);
            yield return null; yield return null;
            Check(cardCarrier.item == glass, "Touching the tape to a backing card transfers the lift");

            MovePointTo(card, () => cardCarrier.Center, BagCenter(PackagingType.PaperBag));
            yield return new WaitForSeconds(0.5f);
            Check(glass.PackagedIn == PackagingType.PaperBag, "Backing card put into the paper bag packages it");

            var pkg = GameObject.Find("Package_E01");
            Check(pkg != null, "A labelled package appears");
            if (pkg == null) yield break;
            yield return null;
            var simple = pkg.GetComponent<XRSimpleInteractable>();
            Check(simple != null && pkg.GetComponent<BoxCollider>() != null, "Package has a solid collider and can be selected");
            var b = TraceUtil.WorldBounds(pkg.transform);
            bool hit = Physics.Raycast(b.center + Vector3.up * 1f, Vector3.down, out var rh, 2f, ~0, QueryTriggerInteraction.Ignore)
                       && rh.collider.transform.IsChildOf(pkg.transform);
            Check(hit, "A ray from above hits the package", hit ? "" : $"hit {(rh.collider != null ? rh.collider.name : "nothing")}");

            if (simple != null)
            {
                Select(simple);
                yield return null; yield return null; yield return null;
                Check(glass.Sealed, "Selecting the package seals it");
                Check(!simple.isSelected, "The package lets go after sealing, so the next press is free");
            }
            Check(m_Mistakes.Count == 1, "Only the deliberate no-ruler close-up was flagged", string.Join(", ", m_Mistakes));
        }

        // ---------------------------------------------------------------- 6. fibre, blood, glove (real tools)

        IEnumerator OtherEvidence()
        {
            EnterScene(SessionMode.Training);
            var fibre = Item("E03"); var blood = Item("E04"); var glove = Item("E06"); var shoe = Item("E05");

            // Fibre with tweezers.
            Document(fibre);
            var tw = FindFirstObjectByType<Tweezers>();
            MovePointTo(tw, () => PrivateVector(tw, "Tip"), fibre.Center);
            Activate(tw); yield return null;
            Check(fibre.Collected, "Tweezer tips on the fibre pick it up");
            var twCarrier = tw.GetComponent<EvidenceCarrier>();
            MovePointTo(tw, () => twCarrier.Center, BagCenter(PackagingType.PaperBag));
            yield return new WaitForSeconds(0.5f);
            Check(fibre.PackagedIn == PackagingType.PaperBag, "Tweezers put into the paper bag package the fibre");
            Do(ProcedureAction.SealPackage, fibre);
            Do(ProcedureAction.ChangeGloves);

            // Blood smear: hidden until the ALS torch shines on it.
            Check(!blood.Discovered, "Blood smear is not found before using the torch");
            var torch = FindFirstObjectByType<ALSTorch>();
            var beam = torch.transform.Find("ALS Beam");
            Check(beam != null, "Torch has a beam");
            if (beam != null)
            {
                Aim(torch, beam, blood.Center, 0.8f, (TowardsSpawn(blood.Center) + Vector3.up * 0.5f).normalized);
                Activate(torch);
                yield return new WaitForSeconds(1.2f);
                Check(blood.Discovered, "Shining the ALS beam on the sill reveals and finds the smear");
                Activate(torch);
            }

            Do(ProcedureAction.PlaceMarker, blood); Do(ProcedureAction.PhotographOverall, blood);
            Do(ProcedureAction.PhotographMidRange, blood); Do(ProcedureAction.PhotographCloseUp, blood);
            var swab = FindFirstObjectByType<Swab>();
            MovePointTo(swab, () => PrivateVector(swab, "Tip"), blood.Center);
            Activate(swab); yield return null;
            Check(blood.Collected, "Swab tip on the stain collects it");
            var swabCarrier = swab.GetComponent<EvidenceCarrier>();
            MovePointTo(swab, () => swabCarrier.Center, BagCenter(PackagingType.PaperBag));
            yield return new WaitForSeconds(0.5f);
            Check(blood.PackagedIn == PackagingType.PaperBag, "Swab put into the paper bag packages the blood");
            Do(ProcedureAction.SealPackage, blood);
            Do(ProcedureAction.ChangeGloves);

            // Dropped glove: picked up by hand once documented.
            Document(glove);
            var gloveGrab = glove.GetComponent<XRGrabInteractable>();
            yield return null;  // let the item enable its grab after documenting
            Check(gloveGrab != null && gloveGrab.enabled, "Glove can be picked up once documented");
            if (gloveGrab != null)
            {
                Select(gloveGrab);
                yield return null;
                Check(glove.Collected, "Picking up the documented glove collects it");
                var interactor = gloveGrab.interactorsSelecting.FirstOrDefault();
                if (interactor != null) gloveGrab.interactionManager.SelectExit(interactor, gloveGrab);
                yield return null;
                var gloveCarrier = glove.GetComponent<EvidenceCarrier>();
                MovePointTo(glove, () => gloveCarrier.Center, BagCenter(PackagingType.PaperBag));
                yield return new WaitForSeconds(0.5f);
                Check(glove.PackagedIn == PackagingType.PaperBag, "Glove put into the paper bag is packaged");
                Do(ProcedureAction.SealPackage, glove);
            }
            Do(ProcedureAction.ChangeGloves);

            // Shoe mark: documented only.
            Document(shoe);
            Check(shoe.Complete, "Shoe mark is complete once marked and photographed");

            Check(m_Mistakes.Count == 0, "No mistakes in this run", string.Join(", ", m_Mistakes));
        }

        // ---------------------------------------------------------------- 7. controls

        IEnumerator ControlsAndGrips()
        {
            var interactors = FindObjectsByType<XRBaseInputInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Check(interactors.Length > 0 && interactors.All(i => i.selectActionTrigger == XRBaseInputInteractor.InputTriggerType.Toggle),
                  "Select is press-once to grab, press-again to drop", $"{interactors.Length} interactors");

            foreach (var tool in new Component[] { FindFirstObjectByType<ForensicCamera>(), FindFirstObjectByType<ALSTorch>(),
                                                   FindFirstObjectByType<Swab>(), FindFirstObjectByType<FingerprintBrush>() })
            {
                if (tool == null) continue;
                var g = tool.GetComponent<XRGrabInteractable>();
                Check(g != null && !g.useDynamicAttach && g.attachTransform != null && g.attachTransform.name == "Grip Point",
                      $"{tool.GetType().Name} has a fixed grip with its working end forward");
            }

            var buttons = FindObjectsByType<ModeButton>(FindObjectsSortMode.None);
            Check(buttons.Length == 2, "Start panel has Training and Assessment buttons");
            var training = buttons.FirstOrDefault(b => b.mode == SessionMode.Training);
            if (training != null)
            {
                Select(training.GetComponent<XRSimpleInteractable>());
                yield return null; yield return null;
                Check(PM.Started && PM.Mode == SessionMode.Training, "Pressing TRAINING starts a Training session");
                Check(!training.transform.parent.gameObject.activeInHierarchy || !training.gameObject.activeInHierarchy, "Start panel hides after choosing");
            }
        }
    }
}
#endif
