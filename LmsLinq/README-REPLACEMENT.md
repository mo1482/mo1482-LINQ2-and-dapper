# LmsLinq replacement

Replace the starter `LmsLinq/Program.cs` with the supplied `Program.cs`.

This file intentionally depends on the official starter source in `SimulationEG/codes/5- LINQ`:
- `LmsLinq/Data/LmsDb.cs`
- `LmsLinq/Data/LmsSeeder.cs` and every `Data/Seed/LmsSeeder.*.cs`
- all 38 files under `LmsLinq/Models/`

Do not replace the seed/models with mock data. The assignment's expected rows are based on `LmsDb.CreateSeeded(seed: 42)`.
