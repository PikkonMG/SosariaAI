using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Server;
using SosariaAI.Admin;
using SosariaAI.Navigation;
using SosariaAI.Navigation.Generation;
using Xunit;
using Xunit.Abstractions;

namespace SosariaAI.Tests.RealMap;

/// <summary>
/// A walker carried off its road into the wild ground finds its way back, and the wild roads
/// lead nowhere a pad carries it off. One full build serves every test here.
/// </summary>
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

    /// <summary>The Trinsic passage landing at the surface, and the pad beside it that sends back down.</summary>
    private const string TrinsicLanding = "tp-1630-3320";

    private const string PadBackDown = "tp-1629-3320";

    /// <summary>The pad west of the passage's upper landings that carries walkers up to the landing above.</summary>
    private const string PadUpToTheSurface = "tp-5899-1411";

    /// <summary>Where the pad up out of the passage's lower pocket sets a walker down.</summary>
    private static readonly Point3D PocketLanding = new(5961, 1408, 59);

    /// <summary>A Trinsic street tile, where a walker from the landing heads home.</summary>
    private static readonly Point3D TrinsicStreet = new(1911, 2810, 0);

    private static readonly Lazy<(NavGraph Graph, TimeSpan Took)> FullBuild = new(Build);

    [RealMapFact(fullBuild: true)]
    public void Generate_Felucca_MinocHillsValley_HasANodeInOneLegThatTheTileWalkReaches()
    {
        var walker = RealMapWorld.Walker();
        var (graph, took) = FullBuild.Value;
        var wild = graph.Nodes.Count(node => node.Name.StartsWith(TerrainRoute.WildNamePrefix, StringComparison.Ordinal));
        output.WriteLine($"{graph.NodeCount} nodes, {wild} wild, built in {took.TotalSeconds:F0} s");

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

    /// <summary>
    /// Nine wild nodes grew from the landing and the pad beside it and walked to the rest of the
    /// world only over the pad, so the landing planned home straight back down the passage.
    /// </summary>
    [RealMapFact(fullBuild: true)]
    public void Generate_Felucca_TrinsicPassageLanding_WalksHomeWithoutThePadBackDown()
    {
        var path = PlanToTrinsic(BootGraph(), TrinsicLanding);

        Assert.DoesNotContain(PadBackDown, path);
    }

    /// <summary>With the landing's walk home whole again, the pocket below plans home up the pads, not round the world.</summary>
    [RealMapFact(fullBuild: true)]
    public void Generate_Felucca_TrinsicPassagePocket_PlansHomeUpThePads()
    {
        var graph = BootGraph();
        var path = PlanToTrinsic(graph, graph.FindNearest(PocketLanding).Name);

        Assert.Contains(PadUpToTheSurface, path);
    }

    /// <summary>The full build as the boot leaves it: dead pads dropped and the links across pads relinked.</summary>
    private static NavGraph BootGraph()
    {
        var walker = RealMapWorld.Walker();
        var nodes = FullBuild.Value.Graph.Nodes.ToList();
        RealMapWorld.DropDeadDataPads(nodes, walker);
        PadCrossings.Drop(nodes, walker, RealMapWorld.IsIndoor);
        var graph = new NavGraph(RealMapWorld.FacetName, nodes);
        NavWorld.MarkIndoor(graph, RealMapWorld.IsIndoor);
        return graph;
    }

    private IReadOnlyList<string> PlanToTrinsic(NavGraph graph, string from)
    {
        Assert.True(graph.TryGetNode(from, out var start));
        var goal = Traveler.PreferredGoal(graph, start.Location, TrinsicStreet);
        Assert.NotNull(goal);
        var path = Traveler.PlanNames(graph, start.Location, goal.Name, RealMapWorld.Walker(), RealMapWorld.IsIndoor, avoid: null, out var why);
        output.WriteLine($"from {from}: {path.Count} nodes: {string.Join(" ", path.Take(8))} {why}");

        Assert.True(path.Count > 0, why);
        return path;
    }

    private static (NavGraph Graph, TimeSpan Took) Build()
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
        return (graph, timer.Elapsed);
    }
}
