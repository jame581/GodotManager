using Xunit.Sdk;
using Xunit.v3;

// Tests share process-wide environment variables, so they must not overlap.
[assembly: Parallelization(Mode = ParallelMode.None)]
