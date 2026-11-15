using Server;
using SosariaAI.Navigation;
using Xunit;
using Xunit.Abstractions;

namespace SosariaAI.Tests.RealMap;

/// <summary>
/// The walled yard north of the Yew bank, on the real Felucca tiles and the live nav graph. Its
/// only gap is in the south wall, toward the bank. Two walkers sent to spots in the yard,
/// (648,812) and (659,812), planned to the node outside the north wall, the nearest one, and
/// stalled at the wall 32 times in one night; nobody ever reached either spot.
/// </summary>
[Collection(RealMapCollection.Name)]
public class RealMapBankSpotTests(ITestOutputHelper output)
{
    /// <summary>A walker on the road north of the bank, where the stalled walks came from.</summary>
    private static readonly Point3D NorthRoad = new(645, 790, 0);

    private static readonly Point3D[] YardSpots = [new(648, 812, 0), new(659, 812, 0)];

    [RealMapFact]
    public void LiveGraph_YardSpotsNorthOfTheYewBank_PlanToANodeWhoseLastLegWalksIn()
    {
        var walker = RealMapWorld.Walker();
        var graph = RealMapWorld.LiveGraph();

        foreach (var spot in YardSpots)
        {
            var nearest = Traveler.PreferredGoal(graph, NorthRoad, spot);
            var goal = Traveler.PreferredGoal(
                graph,
                NorthRoad,
                spot,
                node => TileRoute.Find(node.Location, spot, walker, RealMapWorld.IsIndoor).Count > 0
            );
            output.WriteLine($"{spot}: nearest {nearest?.Name}, walking {goal?.Name}");

            Assert.NotNull(goal);
            Assert.NotEmpty(TileRoute.Find(goal.Location, spot, walker, RealMapWorld.IsIndoor));
        }
    }
}
