using Trace.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Trace.Gameplay
{
    /// <summary>
    /// Spot beside an evidence item where a numbered marker snaps into place.
    /// Accepts markers only, and only once the item has been found.
    /// </summary>
    public class MarkerSocket : XRSocketInteractor
    {
        public EvidenceItem item;

        static bool IsMarker(IXRInteractable interactable) =>
            interactable is Component c && c.GetComponent<EvidenceMarker>() != null;

        public override bool CanHover(IXRHoverInteractable interactable) =>
            base.CanHover(interactable) && IsMarker(interactable) && item != null && item.Discovered;

        public override bool CanSelect(IXRSelectInteractable interactable) =>
            base.CanSelect(interactable) && IsMarker(interactable) && item != null && item.Discovered &&
            (IsSelecting(interactable) || !item.Marked);

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            var pm = ProcedureManager.Instance;
            if (pm != null && item != null && !item.Marked)
                pm.TryAction(ProcedureAction.PlaceMarker, item);
        }
    }
}
