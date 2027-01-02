using Xunit.Sdk;
using Xunit.v3;

// The tests share one machine: its PATH, its app menu and its global install root.
[assembly: Parallelization(Mode = ParallelMode.None)]
