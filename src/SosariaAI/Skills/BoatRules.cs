using System;
using Server;
using Server.Items;
using Server.Logging;
using Server.Multis;
using SosariaAI.Logging;
using SosariaAI.Mobiles;
using SosariaAI.Navigation;

namespace SosariaAI.Skills;

/// <summary>
/// Small boats need a water land tile whose Z matches the place point.
/// Britain dock land is Z 0; the water next to it is about Z -2.
/// Search uses MultiData plus the same water/pier rules as BaseBoat.CanFit.
/// </summary>
public static class BoatRules
{
    private static readonly ILogger logger = SosariaLog.For(typeof(BoatRules));

    public const int SearchRadius = 20;
    public const int MinOpenWater = 0;

    /// <summary>
    /// Open water south of Britain east docks, away from pier posts.
    /// </summary>
    public static readonly Point3D BritainOpenWater = new(1508, 1790, DeepWaterZ);

    public const int WaterLandMin = 168;
    public const int WaterLandMax = 171;
    public const int WaterLandAltMin = 310;
    public const int WaterLandAltMax = 311;
    public const int StaticWaterMin = 0x1796;
    public const int StaticWaterMax = 0x17B2;
    public const int DeepWaterZ = -5;
    public const int HarborWaterZ = -2;
    public const int ShoreZ = 0;
    public const int PlaceZCapacity = 5;

    /// <summary>
    /// The small boat facing north: the only way a small ship deed puts one in
    /// (BaseBoatDeed.OnPlacement fits the new boat's own north ItemID). A fit for another
    /// facing was refused at placement.
    /// </summary>
    public const int SmallBoatNorthId = 0x0;

    public const int NoBoatSerial = 0;

    /// <summary>How far from a plank its user may stand (Plank.OnDoubleClick).</summary>
    public const int PlankUseRange = 8;

    public const string NoPlankWhy = "the boat has no plank";

    public static bool IsWaterLand(int landId) =>
        landId is >= WaterLandMin and <= WaterLandMax or >= WaterLandAltMin and <= WaterLandAltMax;

    public static BaseBoat OwnedBoat(int boatSerial)
    {
        if (boatSerial <= NoBoatSerial)
        {
            return null;
        }

        return World.FindItem((Serial)(uint)boatSerial) is BaseBoat { Deleted: false } boat
            ? boat
            : null;
    }

    /// <summary>
    /// The plank of <paramref name="boat"/> nearer <paramref name="from"/>, or null for a boat
    /// with no plank left.
    /// </summary>
    public static Plank NearerPlank(BaseBoat boat, Point3D from)
    {
        var port = boat?.PPlank is { Deleted: false } p ? p : null;
        var starboard = boat?.SPlank is { Deleted: false } s ? s : null;

        if (port == null || starboard == null)
        {
            return port ?? starboard;
        }

        return NavMetric.Chebyshev(from, starboard.Location) < NavMetric.Chebyshev(from, port.Location) ? starboard : port;
    }

    /// <summary>
    /// Boards <paramref name="boat"/> the way a player does: unlock the nearer plank with the
    /// ship key, use it once to open it and once more to step onto it. Returns null on success,
    /// else the reason.
    /// </summary>
    public static string Board(SosariaCharacter character, BaseBoat boat)
    {
        var plank = NearerPlank(boat, character.Location);

        if (plank == null)
        {
            return NoPlankWhy;
        }

        if (plank.Locked && !UnlockPlank(character, plank))
        {
            return "no key in the pack opens the plank";
        }

        if (!plank.IsOpen)
        {
            character.Use(plank);
        }

        if (!plank.IsOpen)
        {
            return "the plank did not open";
        }

        character.Use(plank);

        if (!boat.Contains(character))
        {
            return "the plank did not take it aboard";
        }

        return null;
    }

    // The ship key the deed gave goes on the plank the way a player aims a key: use it, then target the plank.
    private static bool UnlockPlank(SosariaCharacter character, Plank plank)
    {
        var key = character.Backpack?.FindItemByType<Key>(true, held => held.KeyValue == plank.KeyValue);

        if (key == null)
        {
            return false;
        }

        character.Use(key);
        character.Target?.Invoke(character, plank);
        return !plank.Locked;
    }

    /// <summary>
    /// The boat-relative direction <see cref="BaseBoat.StartMove"/> wants. The engine turns it
    /// into the world direction with <c>(facing + relative) &amp; 7</c>, so this turns the world
    /// direction back with <c>(world - facing) &amp; 7</c>.
    /// </summary>
    public static Direction RelativeDirection(Direction facing, Point3D from, Point3D to) =>
        (Direction)(((int)Utility.GetDirection(from, to) - (int)facing) & (int)Direction.Mask);

    public static Direction RelativeDirection(BaseBoat boat, Point3D target) =>
        RelativeDirection(boat.Facing, boat.Location, target);

    /// <summary>
    /// The next order for a boat sailing toward a target. The engine stops a moving boat by
    /// itself only when its way is blocked (BaseBoat.StopBoat), so a boat that has stopped
    /// after a move order is blocked. A boat that already moves the wanted way keeps going, so
    /// the tiller man does not answer a new order on every tick.
    /// </summary>
    public static BoatSailOrder NextSailOrder(bool ordered, bool moving, Direction heading, Direction wanted)
    {
        if (ordered && !moving)
        {
            return BoatSailOrder.Blocked;
        }

        return moving && heading == wanted ? BoatSailOrder.Keep : BoatSailOrder.Steer;
    }

    public static bool IsWaterStatic(int itemId) =>
        itemId is >= StaticWaterMin and <= StaticWaterMax;

    public static int FillPlaceZs(int waterZ, int landZ, Span<int> dest)
    {
        var n = 0;
        n = AddPlaceZ(dest, n, waterZ);
        n = AddPlaceZ(dest, n, landZ);
        n = AddPlaceZ(dest, n, DeepWaterZ);
        n = AddPlaceZ(dest, n, HarborWaterZ);
        n = AddPlaceZ(dest, n, ShoreZ);
        return n;
    }

    public static bool TryFindFit(Map map, Point3D near, out Point3D fit)
    {
        fit = Point3D.Zero;

        if (map == null || map == Map.Internal)
        {
            return false;
        }

        var land = map.Tiles.GetLandTile(near.X, near.Y);
        logger.Information(
            "Boat search near {Near} land {LandId} z {LandZ} valid {Valid}",
            near,
            land.ID,
            land.Z,
            BaseBoat.IsValidLocation(near, map)
        );

        var parts = MultiData.GetComponents(SmallBoatNorthId);
        var waterCells = 0;
        var found = Point3D.Zero;

        if (parts.Width > 0 && parts.Height > 0 && SearchArea(
            near,
            (x, y) =>
            {
                if (IsWaterCell(map, x, y))
                {
                    waterCells++;
                }

                return TryCell(map, x, y, parts, out found);
            }
        ))
        {
            fit = found;
            logger.Information("Boat fits at {Fit}", fit);
            return true;
        }

        logger.Warning(
            "Boat found no fit near {Near} land {LandId} z {LandZ}; water cells {Water}",
            near,
            land.ID,
            land.Z,
            waterCells
        );
        return false;
    }

    private static bool TryCell(Map map, int x, int y, MultiComponentList parts, out Point3D fit)
    {
        fit = Point3D.Zero;
        var land = map.Tiles.GetLandTile(x, y);
        var waterZ = land.Z;
        var water = IsWaterLand(land.ID);

        foreach (var tile in map.Tiles.GetStaticAndMultiTiles(x, y))
        {
            if (IsWaterStatic(tile.ID))
            {
                water = true;
                waterZ = tile.Z;
                break;
            }
        }

        if (!water)
        {
            return false;
        }

        Span<int> heights = stackalloc int[PlaceZCapacity];
        var heightCount = FillPlaceZs(waterZ, land.Z, heights);

        for (var i = 0; i < heightCount; i++)
        {
            var at = new Point3D(x, y, heights[i]);

            if (BaseBoat.IsValidLocation(at, map) && CanFit(map, at, parts))
            {
                fit = at;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Tries cells in rings round <paramref name="near"/>, nearest ring first, out to
    /// <see cref="SearchRadius"/>. True at the first cell <paramref name="tryCell"/> takes.
    /// </summary>
    internal static bool SearchArea(Point3D near, Func<int, int, bool> tryCell)
    {
        for (var radius = MinOpenWater; radius <= SearchRadius; radius++)
        {
            for (var dy = -radius; dy <= radius; dy++)
            {
                for (var dx = -radius; dx <= radius; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius)
                    {
                        continue;
                    }

                    if (tryCell(near.X + dx, near.Y + dy))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool CanFit(Map map, Point3D p, MultiComponentList parts) =>
        FootprintFits(
            p,
            parts,
            (tx, ty) =>
            {
                var land = map.Tiles.GetLandTile(tx, ty);
                return CellFits(map, land.ID, land.Z, p.Z, tx, ty);
            }
        ) && !ItemsBlock(map, p, parts);

    /// <summary>True when every filled cell of the boat's <paramref name="parts"/> placed at <paramref name="p"/> fits.</summary>
    internal static bool FootprintFits(Point3D p, MultiComponentList parts, Func<int, int, bool> cellFits)
    {
        if (parts == null || parts.Width <= 0 || parts.Height <= 0 || cellFits == null)
        {
            return false;
        }

        for (var x = 0; x < parts.Width; x++)
        {
            for (var y = 0; y < parts.Height; y++)
            {
                if (parts.Tiles[x][y].Length == 0)
                {
                    continue;
                }

                if (!cellFits(p.X + parts.Min.X + x, p.Y + parts.Min.Y + y))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool CellFits(Map map, int landId, int landZ, int placeZ, int x, int y)
    {
        var hasWater = LandWaterAt(landId, landZ, placeZ);

        foreach (var tile in map.Tiles.GetStaticAndMultiTiles(x, y))
        {
            if (!ConsiderStatic(tile.ID, tile.Z, placeZ, ref hasWater))
            {
                return false;
            }
        }

        return hasWater;
    }

    /// <summary>True when water land lies at the boat's place height.</summary>
    internal static bool LandWaterAt(int landId, int landZ, int placeZ) => landZ == placeZ && IsWaterLand(landId);

    /// <summary>
    /// False when the static stands at or above the place height and is no water: a pier post.
    /// Water at the place height sets <paramref name="hasWater"/>.
    /// </summary>
    internal static bool ConsiderStatic(int id, int z, int placeZ, ref bool hasWater)
    {
        if (z == placeZ && IsWaterStatic(id))
        {
            hasWater = true;
            return true;
        }

        return z < placeZ || IsWaterStatic(id);
    }

    private static bool IsWaterCell(Map map, int x, int y)
    {
        var land = map.Tiles.GetLandTile(x, y);

        if (IsWaterLand(land.ID))
        {
            return true;
        }

        foreach (var tile in map.Tiles.GetStaticAndMultiTiles(x, y))
        {
            if (IsWaterStatic(tile.ID))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ItemsBlock(Map map, Point3D p, MultiComponentList parts)
    {
        var bounds = new Rectangle2D(
            p.X + parts.Min.X,
            p.Y + parts.Min.Y,
            parts.Width,
            parts.Height
        );

        foreach (var item in map.GetItemsInBounds(bounds))
        {
            if (item is BaseMulti || item.ItemID > TileData.MaxItemValue || item.Z < p.Z || !item.Visible)
            {
                continue;
            }

            var x = item.X - p.X + parts.Min.X;
            var y = item.Y - p.Y + parts.Min.Y;

            if (x < 0 || x >= parts.Width || y < 0 || y >= parts.Height || parts.Tiles[x][y].Length != 0)
            {
                return true;
            }
        }

        return false;
    }

    private static int AddPlaceZ(Span<int> dest, int n, int z)
    {
        if (n >= dest.Length)
        {
            return n;
        }

        for (var i = 0; i < n; i++)
        {
            if (dest[i] == z)
            {
                return n;
            }
        }

        dest[n] = z;
        return n + 1;
    }
}
