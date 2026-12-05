using TMPro;
using Trace.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Trace.UI
{
    /// <summary>
    /// Head-following panel: training hint, last feedback message, mode/timer/gloves status,
    /// and the performance report when the case is submitted. Plays short feedback tones.
    /// </summary>
    public class FeedbackHUD : MonoBehaviour
    {
        public float distance = 0.9f;
        public float drop = 0.28f;
        public float followSpeed = 4f;
        public float messageSeconds = 5f;

        ProcedureManager m_PM;
        Transform m_Root;
        TextMeshProUGUI m_Hint, m_Message, m_Status, m_Report;
        GameObject m_ReportPanel;
        float m_MessageTimer;
        AudioSource m_Audio;
        AudioClip m_Ok, m_Bad, m_Info;

        void Start()
        {
            m_PM = ProcedureManager.Instance;
            BuildUI();

            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.spatialBlend = 0f;
            m_Ok = Gameplay.TraceUtil.Tone("Correct", 880f, 0.12f);
            m_Bad = Gameplay.TraceUtil.Tone("Mistake", 180f, 0.3f, true);
            m_Info = Gameplay.TraceUtil.Tone("Info", 520f, 0.08f);

            if (m_PM == null) return;
            m_PM.onCorrectAction.AddListener(OnCorrect);
            m_PM.onMistake.AddListener(OnMistake);
            m_PM.onInfo.AddListener(OnInfo);
            m_PM.onCaseSubmitted.AddListener(OnSubmitted);
        }

        void BuildUI()
        {
            var canvasGo = new GameObject("TRACE HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            m_Root = canvasGo.transform;
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 100;
            var rt = (RectTransform)m_Root;
            rt.sizeDelta = new Vector2(900, 700);
            rt.localScale = Vector3.one * 0.0008f;

            var bar = Panel(m_Root, "Feedback", new Vector2(900, 210), new Vector2(0, -230), new Color(0f, 0f, 0f, 0.6f));
            m_Status = MakeText(bar, "Status", new Vector2(860, 40), new Vector2(0, 75), 26, new Color(0.7f, 0.8f, 1f));
            m_Hint = MakeText(bar, "Hint", new Vector2(860, 70), new Vector2(0, 25), 30, new Color(1f, 0.85f, 0.3f));
            m_Message = MakeText(bar, "Message", new Vector2(860, 80), new Vector2(0, -55), 30, Color.white);

            m_ReportPanel = Panel(m_Root, "Report", new Vector2(900, 700), Vector2.zero, new Color(0.02f, 0.03f, 0.06f, 0.92f)).gameObject;
            m_Report = MakeText(m_ReportPanel.transform, "ReportText", new Vector2(840, 660), Vector2.zero, 26, Color.white);
            m_Report.alignment = TextAlignmentOptions.TopLeft;
            m_ReportPanel.SetActive(false);
        }

        static RectTransform Panel(Transform parent, string name, Vector2 size, Vector2 pos, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            go.GetComponent<Image>().color = color;
            return rt;
        }

        static TextMeshProUGUI MakeText(Transform parent, string name, Vector2 size, Vector2 pos, float fontSize, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            var t = go.AddComponent<TextMeshProUGUI>();
            t.fontSize = fontSize;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.Normal;
            return t;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null || m_Root == null) return;

            Vector3 fwd = cam.transform.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = cam.transform.up;
            fwd.Normalize();
            Vector3 target = cam.transform.position + fwd * distance + Vector3.down * (m_ReportPanel.activeSelf ? 0f : drop);
            m_Root.position = Vector3.Lerp(m_Root.position, target, 1f - Mathf.Exp(-followSpeed * Time.deltaTime));
            m_Root.rotation = Quaternion.LookRotation(m_Root.position - cam.transform.position);

            if (m_PM == null) return;
            bool showHint = !m_PM.Started || m_PM.Mode == SimulationMode.Training;
            m_Hint.text = showHint ? m_PM.GetHint() : "";

            string gloves = m_PM.PPE == null ? "" :
                !m_PM.PPE.HasGloves ? "Gloves: OFF" : m_PM.PPE.GlovesClean ? "Gloves: clean" : "Gloves: used";
            float t = m_PM.ElapsedTime;
            m_Status.text = m_PM.Started
                ? $"{m_PM.Mode} mode   |   {Mathf.FloorToInt(t / 60f):00}:{Mathf.FloorToInt(t % 60f):00}   |   {gloves}"
                : "TRACE - Every Contact Leaves a Trace";

            if (m_MessageTimer > 0f)
            {
                m_MessageTimer -= Time.deltaTime;
                if (m_MessageTimer <= 0f) m_Message.text = "";
            }
        }

        void Show(string text, Color color, AudioClip clip)
        {
            m_Message.text = text;
            m_Message.color = color;
            m_MessageTimer = messageSeconds;
            if (clip != null) m_Audio.PlayOneShot(clip);
        }

        void OnCorrect(ProcedureAction action, EvidenceItem item)
        {
            // In Assessment mode stay quiet about correctness, except for neutral confirmations.
            bool assess = m_PM.Mode == SimulationMode.Assessment;
            string text = Describe(action, item);
            Show(text, assess ? Color.white : new Color(0.45f, 1f, 0.5f), assess ? m_Info : m_Ok);
        }

        void OnMistake(MistakeType mistake, string reason)
        {
            if (m_PM.Mode == SimulationMode.Assessment)
                return; // recorded silently; consequences appear in the report
            Show(reason, new Color(1f, 0.4f, 0.35f), m_Bad);
        }

        void OnInfo(string message)
        {
            Show(message, new Color(0.75f, 0.85f, 1f), m_Info);
        }

        void OnSubmitted()
        {
            m_ReportPanel.SetActive(true);
            m_Report.text = PerformanceReport.Build(m_PM);
            m_Hint.text = "";
            m_Audio.PlayOneShot(m_Ok);
        }

        static string Describe(ProcedureAction a, EvidenceItem i)
        {
            string n = i != null ? i.DisplayName : "";
            switch (a)
            {
                case ProcedureAction.SignEntryLog: return "Entry log signed.";
                case ProcedureAction.PutOnGloves: return "Gloves on.";
                case ProcedureAction.PutOnMask: return "Mask on.";
                case ProcedureAction.PutOnOvershoes: return "Overshoes on.";
                case ProcedureAction.ChangeGloves: return "Gloves changed.";
                case ProcedureAction.DiscoverItem: return $"Evidence found: {n}.";
                case ProcedureAction.PlaceMarker: return $"Marker placed: {n}.";
                case ProcedureAction.PhotographOverall: return $"Overall photo taken: {n}.";
                case ProcedureAction.PhotographMidRange: return $"Mid-range photo taken: {n}.";
                case ProcedureAction.PhotographCloseUp: return $"Close-up photo with scale taken: {n}.";
                case ProcedureAction.DevelopPrint: return $"Print developed: {n}.";
                case ProcedureAction.PhotographDevelopedPrint: return $"Developed print photographed: {n}.";
                case ProcedureAction.LiftPrint: return $"Print lifted: {n}.";
                case ProcedureAction.CollectItem: return $"Collected: {n}.";
                case ProcedureAction.PackageItem: return $"Packaged: {n}.";
                case ProcedureAction.SealPackage: return $"Sealed and signed: {n}.";
                case ProcedureAction.SubmitCase: return "Case submitted.";
            }
            return a.ToString();
        }
    }
}
