using System.Collections.Generic;
using System.Text;
using Trace.Core;
using UnityEngine;

namespace Trace.UI
{
    /// <summary>Builds the end-of-case forensic performance report from the session log.</summary>
    public static class PerformanceReport
    {
        static readonly HashSet<string> Documentation = new HashSet<string>
        {
            nameof(ProcedureAction.PlaceMarker), nameof(ProcedureAction.PhotographOverall),
            nameof(ProcedureAction.PhotographMidRange), nameof(ProcedureAction.PhotographCloseUp)
        };
        static readonly HashSet<string> Fingerprints = new HashSet<string>
        {
            nameof(ProcedureAction.DevelopPrint), nameof(ProcedureAction.PhotographDevelopedPrint), nameof(ProcedureAction.LiftPrint)
        };
        static readonly HashSet<string> Collection = new HashSet<string>
        {
            nameof(ProcedureAction.CollectItem), nameof(ProcedureAction.HandleItem), nameof(ProcedureAction.ChangeGloves)
        };
        static readonly HashSet<string> Preservation = new HashSet<string>
        {
            nameof(ProcedureAction.PackageItem), nameof(ProcedureAction.SealPackage)
        };

        public static string Build(ProcedureManager pm)
        {
            var events = pm.EventLog.Events;
            int correct = 0, mistakes = 0;
            if (events != null)
                foreach (var e in events) { if (e.correct) correct++; else mistakes++; }

            int total = pm.Evidence.Count, done = 0, contaminated = 0;
            foreach (var e in pm.Evidence)
            {
                if (e == null) continue;
                if (e.Complete) done++;
                if (e.Contaminated) contaminated++;
            }

            float accuracy = correct + mistakes > 0 ? (float)correct / (correct + mistakes) : 0f;
            float recovered = total > 0 ? (float)done / total : 0f;
            float score = accuracy * 0.6f + recovered * 0.4f;
            string grade = score >= 0.9f ? "A" : score >= 0.8f ? "B" : score >= 0.7f ? "C" : score >= 0.6f ? "D" : "F";
            float t = pm.ElapsedTime;

            var sb = new StringBuilder();
            sb.AppendLine("<size=140%><b>TRACE</b>  Case #001 - The Midnight Heist</size>");
            sb.AppendLine($"Mode: {pm.Mode}");
            sb.AppendLine();
            sb.AppendLine($"<size=160%><b>Grade {grade}</b></size>   (score {score * 100f:0}%)");
            sb.AppendLine($"Evidence recovered: <b>{done} / {total}</b>");
            sb.AppendLine($"Procedural accuracy: <b>{accuracy * 100f:0}%</b>  ({correct} correct, {mistakes} mistakes)");
            sb.AppendLine($"Contamination incidents: <b>{contaminated}</b>");
            sb.AppendLine($"Investigation time: <b>{Mathf.FloorToInt(t / 60f):00}:{Mathf.FloorToInt(t % 60f):00}</b>");
            sb.AppendLine();
            sb.AppendLine("<b>Performance breakdown</b>");
            sb.AppendLine(Category("Scene documentation", events, Documentation));
            sb.AppendLine(Category("Fingerprint recovery", events, Fingerprints));
            sb.AppendLine(Category("Evidence collection", events, Collection));
            sb.AppendLine(Category("Evidence preservation", events, Preservation));
            sb.AppendLine();
            sb.AppendLine("<b>Investigator feedback</b>");

            bool any = false;
            foreach (var e in pm.Evidence)
            {
                if (e == null) continue;
                string n = $"{e.EvidenceId} {e.DisplayName}";
                if (!e.Discovered) { sb.AppendLine($"- {n}: not found."); any = true; continue; }
                if (!e.Complete) { sb.AppendLine($"- {n}: not fully processed."); any = true; }
                if (e.Contaminated) { sb.AppendLine($"- {n}: potentially contaminated."); any = true; }
                if (e.PositionUndocumented) { sb.AppendLine($"- {n}: moved before its position was documented."); any = true; }
                if (e.IntegrityCompromised) { sb.AppendLine($"- {n}: wrong packaging, integrity compromised."); any = true; }
                if (e.PrintQuality < 1f) { sb.AppendLine($"- {n}: over-powdered, print quality reduced."); any = true; }
            }
            if (!any) sb.AppendLine("- Excellent work. Every item was documented, recovered and preserved correctly.");
            return sb.ToString();
        }

        static string Category(string label, IReadOnlyList<ProcedureEventRecord> events, HashSet<string> actions)
        {
            int ok = 0, bad = 0;
            if (events != null)
                foreach (var e in events)
                    if (actions.Contains(e.action)) { if (e.correct) ok++; else bad++; }
            string pct = ok + bad == 0 ? "-" : $"{100f * ok / (ok + bad):0}%";
            return $"{label}: <b>{pct}</b>";
        }
    }
}
