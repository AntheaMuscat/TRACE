#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Trace.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Trace.Testing
{
    /// <summary>
    /// Hypothetical persona testing. Started from TRACE > Analytics > Run Persona Simulation.
    /// Each persona plays the full case in the real crime scene through the same ProcedureManager
    /// the tools use, at their own pace and with the mistakes typical of that kind of user.
    /// Sessions are saved like a real player's (marked as simulated) so the analytics dashboard
    /// can compare the personas. Random choices use a fixed seed, so a run can be repeated exactly.
    /// Editor only: never included in a build.
    /// </summary>
    public class PersonaSimulation : MonoBehaviour
    {
        public const string FlagKey = "TRACE_PERSONA_RUN";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (!UnityEditor.SessionState.GetBool(FlagKey, false)) return;
            UnityEditor.SessionState.SetBool(FlagKey, false);
            var go = new GameObject("TRACE Persona Simulation");
            DontDestroyOnLoad(go);
            go.AddComponent<PersonaSimulation>();
        }

        /// <summary>How one kind of user behaves. Probabilities are per opportunity (per item or per step).</summary>
        public class Persona
        {
            public string name, description;
            public SessionMode mode;
            public float secondsPerStep, paceVariation;   // think-and-move time between actions
            public float enterWithoutLog;                 // walks in before signing the log
            public float photoBeforeMarker, closeUpEarly, noScale;
            public float overPowder, liftEarly, moveEarly;
            public float skipGloveChange, wrongPackaging;
            public float distanceSkill = 1f;              // 1 = always inside the right distance band
            public bool skipsHiddenEvidence;              // never uses the ALS torch, so misses the blood smear
            public int seed;
        }

        public static readonly Persona[] Personas =
        {
            new Persona { name = "Maria (trainee investigator)", mode = SessionMode.Training, seed = 11,
                description = "Police trainee who knows the theory but has never worked a scene. First run, in Training mode.",
                secondsPerStep = 16, paceVariation = 0.5f, photoBeforeMarker = 0.3f, closeUpEarly = 0.25f, noScale = 0.35f,
                overPowder = 0.5f, liftEarly = 0.3f, moveEarly = 0.15f, skipGloveChange = 0.35f, wrongPackaging = 0.3f, distanceSkill = 0.8f },
            new Persona { name = "Maria (trainee investigator)", mode = SessionMode.Assessment, seed = 12,
                description = "The same trainee a week later, assessed without hints.",
                secondsPerStep = 12, paceVariation = 0.4f, photoBeforeMarker = 0.05f, closeUpEarly = 0.05f, noScale = 0.15f,
                overPowder = 0.25f, liftEarly = 0.05f, skipGloveChange = 0.15f, wrongPackaging = 0.1f, distanceSkill = 0.9f },
            new Persona { name = "James (experienced CSI officer)", mode = SessionMode.Assessment, seed = 21,
                description = "Fifteen years of scene work; uses the simulation for refresher assessment.",
                secondsPerStep = 8, paceVariation = 0.3f, noScale = 0.05f, overPowder = 0.1f, skipGloveChange = 0.05f, distanceSkill = 1f },
            new Persona { name = "Sam (first-time VR user)", mode = SessionMode.Training, seed = 31,
                description = "Criminology student who has never used VR; understands the steps but struggles with the controls.",
                secondsPerStep = 26, paceVariation = 0.7f, enterWithoutLog = 1f, photoBeforeMarker = 0.15f, closeUpEarly = 0.2f,
                noScale = 0.6f, overPowder = 0.6f, liftEarly = 0.2f, skipGloveChange = 0.2f, wrongPackaging = 0.15f, distanceSkill = 0.55f },
            new Persona { name = "Sam (first-time VR user)", mode = SessionMode.Training, seed = 32,
                description = "Sam's second Training run, now used to the controls.",
                secondsPerStep = 17, paceVariation = 0.5f, photoBeforeMarker = 0.05f, closeUpEarly = 0.05f, noScale = 0.25f,
                overPowder = 0.3f, skipGloveChange = 0.1f, wrongPackaging = 0.05f, distanceSkill = 0.8f },
            new Persona { name = "Alex (rushed officer)", mode = SessionMode.Assessment, seed = 41,
                description = "Confident officer under time pressure who cuts corners and skips the ALS search.",
                secondsPerStep = 6, paceVariation = 0.4f, enterWithoutLog = 1f, photoBeforeMarker = 0.4f, closeUpEarly = 0.4f,
                noScale = 0.5f, overPowder = 0.3f, liftEarly = 0.4f, moveEarly = 0.6f, skipGloveChange = 0.7f, wrongPackaging = 0.5f,
                distanceSkill = 0.6f, skipsHiddenEvidence = true },
        };

        Persona m_P;
        System.Random m_Rng;
        float m_SimTime;
        DateTime m_Clock;
        readonly List<string> m_Summary = new List<string>();

        static ProcedureManager PM => ProcedureManager.Instance;

        IEnumerator Start()
        {
            m_Clock = DateTime.Now.Date.AddHours(9);   // simulated sessions start at 09:00 today, one after another
            ProcedureLogger.Simulated = true;
            ProcedureLogger.Clock = () => m_SimTime;

            foreach (var persona in Personas)
            {
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
                yield return null; yield return null;
                yield return new WaitForSeconds(0.5f);
                if (PM == null) { Debug.LogError("[TRACE PERSONA] No ProcedureManager in the scene."); break; }

                m_P = persona;
                m_Rng = new System.Random(persona.seed);
                m_SimTime = 0f;
                ProcedureLogger.PlayerLabel = persona.name;
                ProcedureLogger.StartTimeOverride = m_Clock;

                Exception error = null;
                try { Play(); } catch (Exception ex) { error = ex; }
                if (error != null) Debug.LogError($"[TRACE PERSONA] {persona.name}: {error}");

                var s = PM.EventLog.Session;
                if (s != null)
                {
                    if (!PM.Submitted) { PM.EventLog.Summarise(PM, false); PM.EventLog.Save(); }
                    m_Summary.Add($"{persona.name} | {persona.mode} | {s.durationSeconds / 60f:0.0} min | {s.mistakes} mistakes | score {s.score * 100f:0}% ({s.grade})");
                    m_Clock = m_Clock.AddSeconds(s.durationSeconds + 20 * 60);
                }
                yield return null;
            }

            ProcedureLogger.Simulated = false;
            ProcedureLogger.Clock = () => Time.time;
            ProcedureLogger.StartTimeOverride = null;
            ProcedureLogger.PlayerLabel = "Player";
            Debug.Log("[TRACE PERSONA] Finished " + m_Summary.Count + " sessions:\n" + string.Join("\n", m_Summary));
            UnityEditor.EditorApplication.isPlaying = false;
            UnityEditor.SessionState.SetBool("TRACE_PERSONA_OPEN_DASHBOARD", true);
        }

        // ------------------------------------------------------------ behaviour

        bool Chance(float p) => p > 0f && m_Rng.NextDouble() < p;
        float Range(float a, float b) => a + (float)m_Rng.NextDouble() * (b - a);

        void Wait(float factor = 1f)
        {
            float v = Range(1f - m_P.paceVariation, 1f + m_P.paceVariation);
            m_SimTime += Mathf.Max(1f, m_P.secondsPerStep * factor * v);
        }

        bool Do(ProcedureAction a, EvidenceItem i = null, PackagingType p = PackagingType.None, float value = -1f)
        {
            Wait();
            return PM.TryAction(a, i, p, value);
        }

        /// <summary>Camera distance for a photo: inside the correct band, or off by a little for less skilled users.</summary>
        float Distance(ProcedureAction photo)
        {
            float lo, hi;
            switch (photo)
            {
                case ProcedureAction.PhotographOverall: lo = 1.6f; hi = 2.8f; break;
                case ProcedureAction.PhotographMidRange: lo = 0.65f; hi = 1.45f; break;
                default: lo = 0.2f; hi = 0.58f; break;
            }
            float d = Range(lo, hi);
            if (!Chance(m_P.distanceSkill)) d += Range(-0.25f, 0.25f);   // less precise placement, stays near the band
            return Mathf.Clamp(d, 0.15f, 3.2f);
        }

        void Photo(ProcedureAction photo, EvidenceItem e)
        {
            // Less skilled users sometimes need a second attempt to frame the item: extra time, same result.
            if (!Chance(m_P.distanceSkill)) Wait(0.8f);
            Do(photo, e, PackagingType.None, Distance(photo));
        }

        void Play()
        {
            var p = m_P;
            PM.BeginSession(p.mode);
            Wait(1.5f);

            // Scene entry and PPE.
            if (Chance(p.enterWithoutLog))
            {
                Wait();
                PM.Flag(MistakeType.EnteredWithoutSigningLog, null,
                        p.mode == SessionMode.Training
                            ? "You must sign the entry log and put on gloves, mask and overshoes before entering the scene."
                            : "Entered the scene without signing the log and wearing full PPE.",
                        ProcedureAction.SignEntryLog);
                Wait(1.5f);   // sent back / walks back to the hallway
            }
            Do(ProcedureAction.SignEntryLog);
            Do(ProcedureAction.PutOnGloves);
            Do(ProcedureAction.PutOnMask);
            Do(ProcedureAction.PutOnOvershoes);
            Wait(2f);   // walks into the apartment

            EvidenceItem lastHandled = null;
            foreach (var e in PM.Evidence)
            {
                if (e.RequiresALS && p.skipsHiddenEvidence) continue;

                Wait(e.RequiresALS ? 3f : 1.5f);   // searching; the blood smear needs the ALS torch
                Do(ProcedureAction.DiscoverItem, e);

                if (Chance(p.photoBeforeMarker))
                    Photo(ProcedureAction.PhotographOverall, e);   // blocked in Training; recorded in Assessment
                if (Chance(p.moveEarly) && !e.DocumentOnly && e.Type != EvidenceType.LatentPrint)
                {
                    Wait();
                    PM.ReportHandled(e);   // picks it up before documenting
                }

                Do(ProcedureAction.PlaceMarker, e);
                if (!e.PhotoOverall) Photo(ProcedureAction.PhotographOverall, e);
                if (Chance(p.closeUpEarly)) CloseUp(e, skipRuler: false);
                if (!e.PhotoMidRange) Photo(ProcedureAction.PhotographMidRange, e);
                if (!e.PhotoCloseUp)
                {
                    if (Chance(p.noScale)) CloseUp(e, skipRuler: true);
                    if (!e.PhotoCloseUp && (p.mode == SessionMode.Training || !Chance(0.4f))) CloseUp(e, skipRuler: false);
                }

                if (e.DocumentOnly) continue;

                // Gloves: change before handling a new item, unless this persona forgets.
                if (lastHandled != null && lastHandled != e)
                {
                    if (!Chance(p.skipGloveChange)) Do(ProcedureAction.ChangeGloves);
                }

                if (e.Type == EvidenceType.LatentPrint)
                {
                    Wait(1.5f);   // loads the brush and dusts
                    Do(ProcedureAction.DevelopPrint, e);
                    if (Chance(p.overPowder))
                    {
                        Wait(0.5f);
                        PM.Flag(MistakeType.OverPowdered, e, "Too much powder: the ridge detail is filling in.", ProcedureAction.DevelopPrint);
                    }
                    if (Chance(p.liftEarly)) Do(ProcedureAction.LiftPrint, e);
                    if (!e.DevelopedPrintPhotographed) Photo(ProcedureAction.PhotographDevelopedPrint, e);
                    if (!e.Collected && !Do(ProcedureAction.LiftPrint, e)) { Do(ProcedureAction.ChangeGloves); Do(ProcedureAction.LiftPrint, e); }
                    Wait(0.7f);   // backing card
                }
                else
                {
                    if (!Do(ProcedureAction.CollectItem, e)) { Do(ProcedureAction.ChangeGloves); Do(ProcedureAction.CollectItem, e); }
                }
                lastHandled = e;

                Wait(1.2f);   // walks to the packaging table
                if (Chance(p.wrongPackaging))
                    Do(ProcedureAction.PackageItem, e, PackagingType.PlasticBag);
                if (e.PackagedIn == PackagingType.None)
                    Do(ProcedureAction.PackageItem, e, e.CorrectPackaging);
                Do(ProcedureAction.SealPackage, e);
            }

            Wait(1.5f);
            if (!Do(ProcedureAction.SubmitCase) && p.mode == SessionMode.Training)
            {
                // Training blocks an incomplete case: the persona goes back for what is missing (should not normally happen).
                foreach (var e in PM.Evidence.Where(x => !x.Complete))
                    Debug.LogWarning($"[TRACE PERSONA] {p.name}: {e.EvidenceId} incomplete at submit.");
            }
        }

        void CloseUp(EvidenceItem e, bool skipRuler)
        {
            float d = Distance(ProcedureAction.PhotographCloseUp);
            Wait(skipRuler ? 0.6f : 1.2f);   // placing the ruler takes a moment
            if (skipRuler)
                PM.Flag(MistakeType.NoScaleInPhoto, e, "Close-up photos need the scale ruler placed next to the evidence.", ProcedureAction.PhotographCloseUp, d);
            else
                PM.TryAction(ProcedureAction.PhotographCloseUp, e, PackagingType.None, d);
        }
    }
}
#endif
