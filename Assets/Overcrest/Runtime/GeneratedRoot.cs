using UnityEngine;

namespace Overcrest
{
    /// <summary>
    /// Marks the object under which everything generated is collected. Objects that are not saved survive some editor
    /// operations; the mark makes it possible to find and remove such leftovers.
    /// </summary>
    [AddComponentMenu("")]
    internal sealed class GeneratedRoot : MonoBehaviour
    {
        public static void RemoveLeftovers()
        {
            foreach (GeneratedRoot root in Resources.FindObjectsOfTypeAll<GeneratedRoot>())
            {
                if (root != null) Bag.Remove(root.gameObject);
            }
        }
    }
}
