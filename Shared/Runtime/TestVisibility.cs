#if !UNITY_5_3_OR_NEWER
// Allows the headless scenario runner to arrange deterministic board positions.
// Neither Unity builds nor externally submitted commands expose the scenario hooks.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tide.Simulation.Tests")]
#endif
