using UnityEngine;
namespace Sunflower
{
    // The first Scene view click picks the shutter. Children stay editable in the hierarchy.
    [SelectionBase, DisallowMultipleComponent]
    public sealed class RollAssembly : MonoBehaviour { }
}
