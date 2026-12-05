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
        public float time;
        public string action;
        public string evidenceId;
        public bool correct;
        public string mistake;
        public string note;
    }

    [Serializable]
    class ProcedureSession
    {
        public string sessionId;
        public string mode;
        public string startedAt;
        public List<ProcedureEventRecord> events = new List<ProcedureEventRecord>();
    }

    /// <summary>
    /// Records every procedure event with a timestamp and saves the session as JSON
    /// in Application.persistentDataPath when the session ends.
    /// </summary>
    public class ProcedureLogger : MonoBehaviour
    {
        ProcedureSession m_Session;
        float m_StartTime;

        public IReadOnlyList<ProcedureEventRecord> Events => m_Session?.events;

        public void BeginSession(SimulationMode mode)
        {
            m_StartTime = Time.time;
            m_Session = new ProcedureSession
            {
                sessionId = Guid.NewGuid().ToString("N").Substring(0, 8),
                mode = mode.ToString(),
                startedAt = DateTime.Now.ToString("s")
            };
        }

        public void Record(ProcedureAction action, EvidenceItem item, MistakeType mistake, string note = null)
        {
            if (m_Session == null)
                return;

            m_Session.events.Add(new ProcedureEventRecord
            {
                time = Time.time - m_StartTime,
                action = action.ToString(),
                evidenceId = item != null ? item.EvidenceId : string.Empty,
                correct = mistake == MistakeType.None,
                mistake = mistake == MistakeType.None ? string.Empty : mistake.ToString(),
                note = note ?? string.Empty
            });
        }

        public string Save()
        {
            if (m_Session == null)
                return null;

            var path = Path.Combine(Application.persistentDataPath, $"trace_session_{m_Session.sessionId}.json");
            File.WriteAllText(path, JsonUtility.ToJson(m_Session, true));
            Debug.Log($"[TRACE] Session saved to {path}");
            return path;
        }

        void OnApplicationQuit()
        {
            Save();
        }
    }
}
