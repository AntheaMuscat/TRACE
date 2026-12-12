using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Trace.Core
{
    /// <summary>One recorded procedure event.</summary>
    [Serializable]
    public class ProcedureEventRecord
    {
        /// <summary>Seconds since the session started.</summary>
        public float time;
        public string action;
        public string evidenceId;
        public bool correct;
        public string mistake;
        public string note;
        /// <summary>A measurement for the interaction, e.g. camera distance in metres for photos; -1 when none.</summary>
        public float value = -1f;
    }

    /// <summary>Per-evidence result written at the end of a session.</summary>
    [Serializable]
    public class EvidenceResult
    {
        public string evidenceId;
        public string name;
        public bool found, documented, collected, isSealed, complete;
        public bool contaminated, integrityCompromised, positionUndocumented;
        public float printQuality = 1f;
    }

    /// <summary>A whole session as saved to disk and read by the analytics dashboard.</summary>
    [Serializable]
    public class ProcedureSession
    {
        public int version = 2;
        public string sessionId;
        public string player;
        /// <summary>True for sessions played by the persona simulation rather than a person.</summary>
        public bool simulated;
        public string mode;
        public string startedAt;
        public string endedAt;
        public bool submitted;
        public float durationSeconds;
        public int correctActions;
        public int mistakes;
        public float accuracy;
        public float evidenceRecovered;
        public float score;
        public string grade;
        public List<EvidenceResult> evidence = new List<EvidenceResult>();
        public List<ProcedureEventRecord> events = new List<ProcedureEventRecord>();
    }

    /// <summary>
    /// Records every procedure event with a timestamp and a measured value where one exists,
    /// and saves the session, with a summary of the outcome, as JSON in
    /// Application.persistentDataPath when the case is submitted or the app closes.
    /// </summary>
    public class ProcedureLogger : MonoBehaviour
    {
        /// <summary>Name shown for the player in the analytics (a persona name during persona testing).</summary>
        public static string PlayerLabel = "Player";

        /// <summary>Clock used for timestamps. Persona simulations replace it with simulated time.</summary>
        public static Func<float> Clock = () => Time.time;

        /// <summary>Set by the persona simulation so its sessions are marked as simulated in the analytics.</summary>
        public static bool Simulated;

        /// <summary>Optional start time for the next session (used by the persona simulation).</summary>
        public static DateTime? StartTimeOverride;

        ProcedureSession m_Session;
        float m_StartTime;
        bool m_Saved;

        public IReadOnlyList<ProcedureEventRecord> Events => m_Session?.events;
        public ProcedureSession Session => m_Session;
        public float Elapsed => m_Session == null ? 0f : Clock() - m_StartTime;

        public void BeginSession(SessionMode mode)
        {
            m_StartTime = Clock();
            m_Saved = false;
            m_Session = new ProcedureSession
            {
                sessionId = Guid.NewGuid().ToString("N").Substring(0, 8),
                player = string.IsNullOrEmpty(PlayerLabel) ? "Player" : PlayerLabel,
                mode = mode.ToString(),
                simulated = Simulated,
                startedAt = (StartTimeOverride ?? DateTime.Now).ToString("s")
            };
        }

        public void Record(ProcedureAction action, EvidenceItem item, MistakeType mistake, string note = null, float value = -1f)
        {
            if (m_Session == null)
                return;

            m_Session.events.Add(new ProcedureEventRecord
            {
                time = Clock() - m_StartTime,
                action = action.ToString(),
                evidenceId = item != null ? item.EvidenceId : string.Empty,
                correct = mistake == MistakeType.None,
                mistake = mistake == MistakeType.None ? string.Empty : mistake.ToString(),
                note = note ?? string.Empty,
                value = value
            });
        }

        /// <summary>Fills in the outcome summary from the current state of the case.</summary>
        public void Summarise(ProcedureManager pm, bool submitted)
        {
            if (m_Session == null || pm == null)
                return;

            var s = m_Session;
            s.submitted = submitted;
            s.endedAt = (StartTimeOverride.HasValue ? StartTimeOverride.Value.AddSeconds(Clock() - m_StartTime) : DateTime.Now).ToString("s");
            s.durationSeconds = Clock() - m_StartTime;
            s.correctActions = 0;
            s.mistakes = 0;
            foreach (var e in s.events)
            {
                if (e.correct) s.correctActions++;
                else s.mistakes++;
            }

            s.evidence.Clear();
            int done = 0;
            foreach (var item in pm.Evidence)
            {
                if (item == null) continue;
                if (item.Complete) done++;
                s.evidence.Add(new EvidenceResult
                {
                    evidenceId = item.EvidenceId,
                    name = item.DisplayName,
                    found = item.Discovered,
                    documented = item.Documented,
                    collected = item.Collected,
                    isSealed = item.Sealed,
                    complete = item.Complete,
                    contaminated = item.Contaminated,
                    integrityCompromised = item.IntegrityCompromised,
                    positionUndocumented = item.PositionUndocumented,
                    printQuality = item.PrintQuality
                });
            }

            int total = s.evidence.Count;
            s.accuracy = s.correctActions + s.mistakes > 0 ? (float)s.correctActions / (s.correctActions + s.mistakes) : 0f;
            s.evidenceRecovered = total > 0 ? (float)done / total : 0f;
            s.score = s.accuracy * 0.6f + s.evidenceRecovered * 0.4f;
            s.grade = s.score >= 0.9f ? "A" : s.score >= 0.8f ? "B" : s.score >= 0.7f ? "C" : s.score >= 0.6f ? "D" : "F";
        }

        public string Save()
        {
            if (m_Session == null)
                return null;

            if (m_Session.endedAt == null && ProcedureManager.Instance != null)
                Summarise(ProcedureManager.Instance, ProcedureManager.Instance.Submitted);

            var path = Path.Combine(Application.persistentDataPath, $"trace_session_{m_Session.sessionId}.json");
            File.WriteAllText(path, JsonUtility.ToJson(m_Session, true));
            m_Saved = true;
            Debug.Log($"[TRACE] Session saved to {path}");
            return path;
        }

        void OnApplicationQuit()
        {
            // An unfinished session is still saved, so the analytics can show where players stopped.
            if (!m_Saved) Save();
        }
    }
}
