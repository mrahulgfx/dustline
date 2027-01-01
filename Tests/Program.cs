using Dustline.Tests;
using Dustline.Tests.Engine;
using Dustline.Tests.Rendering;

// Without arguments everything runs. Naming parts runs only those, so that several processes can share the work.
// All tests that use the graphics card are in the last part: never start that one twice at the same time.
(string Name, Action<TestRunner>[] Suites)[] parts =
[
    ("world", [FixedTimestepLoopTests.Register, CollisionAndMovementTests.Register, RunTests.Register, JumpTests.Register, SmoothMotionTests.Register, TerrainAndEnvironmentTests.Register, CameraMathTests.Register]),
    ("soldiers", [SoldierTests.Register]),
    ("combat", [CombatTests.Register, ShotTests.Register]),
    ("guns", [ArsenalTests.Register]),
    ("audio", [AudioTests.Register]),
    ("guards", [GuardTests.Register]),
    ("editor", [EditorTests.Register]),
    ("hud", [HudTests.Register]),
    ("waves", [WaveTests.Register]),
    ("supplies", [SupplyTests.Register]),
    ("raid", [RaidTests.Register]),
    ("briefing", [BriefingTests.Register]),
    ("mission2", [MissionTests.Of(2)]),
    ("mission3", [MissionTests.Of(3)]),
    ("mission4", [MissionTests.Of(4)]),
    ("mission5", [MissionTests.Of(5)]),
    ("rendering", [AssetAndConfigTests.Register, GraphicsResourcesAndMeshTests.Register, AssetPipelineFoundationTests.Register,
        ResourceDisposalTests.Register, DirectX12RendererTests.Register, OverlayTests.Register])
];

if (args.FirstOrDefault(arg => !parts.Any(part => part.Name == arg)) is string unknown)
{
    Console.Error.WriteLine($"There is no part '{unknown}'. Parts: {string.Join(", ", parts.Select(part => part.Name))}.");
    return 2;
}

var runner = new TestRunner();
foreach (var part in parts.Where(part => args.Length == 0 || args.Contains(part.Name)))
{
    foreach (Action<TestRunner> register in part.Suites)
    {
        register(runner);
    }
}

return runner.Summarize();
