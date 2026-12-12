using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Trace.Interaction
{
    /// <summary>
    /// Simpler controls: press Select (G in the simulator, grip on a controller) once to pick an
    /// object up and once more to put it down, instead of holding the button the whole time.
    /// Buttons and stations (entry log, PPE, mode buttons, packages, tablet) still work with a
    /// single press: they are released straight after they react, so the next press is free.
    /// Starts automatically in every scene; nothing needs adding to the scene.
    /// </summary>
    public class ToggleGrab : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (FindAnyObjectByType<ToggleGrab>() != null) return;
            var go = new GameObject("TRACE Toggle Grab");
            DontDestroyOnLoad(go);
            go.AddComponent<ToggleGrab>();
        }

        readonly HashSet<XRBaseInputInteractor> m_Interactors = new HashSet<XRBaseInputInteractor>();
        readonly HashSet<XRSimpleInteractable> m_Buttons = new HashSet<XRSimpleInteractable>();
        readonly HashSet<XRInteractionManager> m_Managers = new HashSet<XRInteractionManager>();
        float m_NextScan;

        void Update()
        {
            // Rescan now and then so interactors and buttons created later are covered too.
            if (Time.unscaledTime < m_NextScan) return;
            m_NextScan = Time.unscaledTime + 0.5f;

            foreach (var i in FindObjectsByType<XRBaseInputInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!m_Interactors.Add(i)) continue;
                i.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.Toggle;
            }

            foreach (var b in FindObjectsByType<XRSimpleInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                AddButton(b);

            // Buttons created during play (such as evidence packages) are picked up the moment they register.
            foreach (var m in FindObjectsByType<XRInteractionManager>(FindObjectsSortMode.None))
                if (m_Managers.Add(m))
                    m.interactableRegistered += OnInteractableRegistered;
        }

        void OnInteractableRegistered(InteractableRegisteredEventArgs args)
        {
            if (args.interactableObject is XRSimpleInteractable b) AddButton(b);
        }

        void AddButton(XRSimpleInteractable b)
        {
            if (b == null || !m_Buttons.Add(b)) return;
            b.selectEntered.AddListener(OnButtonPressed);
        }

        void OnButtonPressed(SelectEnterEventArgs args)
        {
            if (args.interactableObject is XRSimpleInteractable button)
                StartCoroutine(Release(button));
        }

        // Let the button's own listeners run this frame, then let go of it.
        static IEnumerator Release(XRSimpleInteractable button)
        {
            yield return null;
            if (button == null || !button.isSelected || button.interactionManager == null) yield break;
            var holders = new List<IXRSelectInteractor>(button.interactorsSelecting);
            foreach (var interactor in holders)
                button.interactionManager.SelectExit(interactor, button);
        }

        void OnDestroy()
        {
            foreach (var m in m_Managers)
                if (m != null) m.interactableRegistered -= OnInteractableRegistered;
            foreach (var b in m_Buttons)
                if (b != null) b.selectEntered.RemoveListener(OnButtonPressed);
        }
    }
}
