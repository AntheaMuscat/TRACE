using UnityEngine;

namespace Trace.Core
{
    /// <summary>
    /// Tracks the investigator's personal protective equipment and whether the
    /// current gloves have touched an evidence item.
    /// </summary>
    public class PlayerPPE : MonoBehaviour
    {
        public bool HasGloves { get; private set; }
        public bool HasMask { get; private set; }
        public bool HasOvershoes { get; private set; }

        /// <summary>The evidence item the current gloves last handled, or null if the gloves are clean.</summary>
        public EvidenceItem GlovesLastHandled { get; private set; }

        public bool FullyEquipped => HasGloves && HasMask && HasOvershoes;
        public bool GlovesClean => GlovesLastHandled == null;

        public void PutOn(ProcedureAction item)
        {
            switch (item)
            {
                case ProcedureAction.PutOnGloves: HasGloves = true; GlovesLastHandled = null; break;
                case ProcedureAction.PutOnMask: HasMask = true; break;
                case ProcedureAction.PutOnOvershoes: HasOvershoes = true; break;
            }
        }

        public void MarkHandled(EvidenceItem item)
        {
            if (HasGloves)
                GlovesLastHandled = item;
        }

        public void ChangeGloves()
        {
            HasGloves = true;
            GlovesLastHandled = null;
        }
    }
}
