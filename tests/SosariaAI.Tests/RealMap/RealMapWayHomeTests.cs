using System.Diagnostics;
using System.Linq;
using Server;
using SosariaAI.Admin;
using SosariaAI.Navigation;
using SosariaAI.Navigation.Generation;
using Xunit;
using Xunit.Abstractions;

namespace SosariaAI.Tests.RealMap;

/// <summary>A walker carried off its road into the wild ground finds its way back.</summary>
[Collection(RealMapCollection.Name)]
public class RealMapWayHomeTests(ITestOutputHelper output)
{
    /// <summary>
    /// Spots in the Minoc hills valley where bots fled from fights and found no road back:
    /// the nearest node stood 41 to 55 tiles off, past a leg, and the walk out ran about 300
    /// tiles round the hills.
    /// </summary>
    private static readonly Point3D[] MinocHillsValley =
    [
        new(2238, 628, 0),
        new(2224, 643, 0),
        new(2281, 539, 0)
    ];

    [RealMapFact(fullBuild: true)]
    public void Generate_Felucca_MinocHillsValley_HasANodeInOneLegThatTheTileWalkReaches()
    {
        var walker = RealMapWorld.Walker();
        var timer = Stopwatch.StartNew();

        Assert.True(
            WorldGenerator.TryGenerate(
                RealMapWorld.FacetName,
                RealMapWorld.ServerDataRoot,
                WorldSetupRules.T2ASpawnSets,
                walker,
                out var graph,
                out _,
                groundZ: (x, y) => Standable.TryFindGround(RealMapWorld.Felucca, x, y, out var z) ? z : 0,
                isIndoor: RealMapWorld.IsIndoor
            )
        );
        timer.Stop();
        var wild = graph.Nodes.Count(node => node.Name.StartsWith(TerrainRoute.WildNamePrefix, System.StringComparison.Ordinal));
        output.WriteLine($"{graph.NodeCount} nodes, {wild} wild, built in {timer.Elapsed.TotalSeconds:F0} s");

        foreach (var spot in MinocHillsValley)
        {
            var spotOnFloor = new Point3D(spot.X, spot.Y, walker.FloorNear(spot.X, spot.Y, spot.Z) ?? spot.Z);
            var goals = Traveler.GoalNodes(graph, spotOnFloor).Where(node => !node.Indoor).Select(node => node.Location).ToList();
            var route = TileRoute.FindAny(spotOnFloor, goals, walker, RealMapWorld.IsIndoor, out var why);
            output.WriteLine($"{spotOnFloor}: {goals.Count} nodes in a leg, route {route.Count} ({why})");

            Assert.NotEmpty(goals);
            Assert.NotEmpty(route);
        }
    }
}
