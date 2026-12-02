RVO2-CS v2.0.1, commit `5b7147d36d5cc6310c8e74c6955145c0fdc5fe06`.
Source: https://github.com/snape/RVO2-CS/tree/v2.0.1

The unmodified upstream C# sources are in src/ and licensed under Apache 2.0.
HullOrcaSolver.cs is the HY-Sandbox adapter and lives in the same compilation
assembly so it can use the internal Agent without editing upstream files. It
uses only the velocity solve with caller-provided neighbors on Unity's main thread.
