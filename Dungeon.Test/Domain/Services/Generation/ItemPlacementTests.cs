using Dungeon.Domain.Entities;
using Dungeon.Domain.Enums;
using Dungeon.Domain.Services.Generation;
using Dungeon.Domain.ValueObjects;
using Dungeon.Test.TestSupport;
using FluentAssertions;

namespace Dungeon.Test.Domain.Services.Generation;

/// <summary>
/// US-DUNGEON-08: Dungeon places the items, Reward decides what they hold. Each test names
/// the acceptance criterion or the risk of the story it covers, on fifty different seeds.
/// </summary>
public class ItemPlacementTests
{
    /// <summary>The most treasure spots a single treasure room template offers.</summary>
    private static readonly int MostSpotsPerTreasureRoom = RoomTemplates
        .All.Where(template => template.RoomTypes.Contains(RoomType.Treasure))
        .Max(template =>
            template.Rows.Sum(row => row.Count(tile => tile == RoomTemplate.TreasureSpot))
        );

    [Theory]
    [MemberData(nameof(DungeonTestData.FiftySeeds), MemberType = typeof(DungeonTestData))]
    public void Generate_AnySeed_PutsAtLeastOneItemOnEveryFloor(ulong seedValue)
    {
        // Act (AC-1, risk "no item")
        GeneratedDungeon dungeon = DungeonTestData.Generate(new Seed(seedValue));

        // Assert: every floor rewards exploration, not only some of them.
        dungeon
            .Floors.Should()
            .OnlyContain(floor => floor.Elements.Any(element => element.Type == ElementType.Item));
    }

    [Theory]
    [MemberData(nameof(DungeonTestData.FiftySeeds), MemberType = typeof(DungeonTestData))]
    public void Generate_AnySeed_KeepsItemsScarce(ulong seedValue)
    {
        foreach (DungeonFloor floor in DungeonTestData.Generate(new Seed(seedValue)).Floors)
        {
            // Arrange: one treasure room in ten, each with the spots of its template.
            int treasureRooms = floor.Rooms.Count(room => room.Type == RoomType.Treasure);
            int items = floor.Elements.Count(element => element.Type == ElementType.Item);

            // Assert (risk "too many items")
            treasureRooms.Should().BeLessThanOrEqualTo(Math.Max(1, floor.Rooms.Count / 10));
            items.Should().BeLessThanOrEqualTo(treasureRooms * MostSpotsPerTreasureRoom);
        }
    }

    [Theory]
    [MemberData(nameof(DungeonTestData.FiftySeeds), MemberType = typeof(DungeonTestData))]
    public void Generate_AnySeed_PutsEveryItemOnAFloorTileInsideItsRoom(ulong seedValue)
    {
        foreach (DungeonFloor floor in DungeonTestData.Generate(new Seed(seedValue)).Floors)
        {
            foreach (
                DungeonElement item in floor.Elements.Where(element =>
                    element.Type == ElementType.Item
                )
            )
            {
                // Assert (AC-4): the room exists, holds the item, and the hero can step on it.
                floor.Rooms.Should().Contain(room => room.Id == item.RoomId);
                floor.GetRoomId(item.Position).Should().Be(item.RoomId);
                floor.Rooms[item.RoomId].Interior.Contains(item.Position).Should().BeTrue();
                floor.IsWalkable(item.Position).Should().BeTrue();
            }
        }
    }

    [Theory]
    [MemberData(nameof(DungeonTestData.FiftySeeds), MemberType = typeof(DungeonTestData))]
    public void Generate_SameSeedTwice_PlacesTheSameItemsWithTheSameIds(ulong seedValue)
    {
        // Act (AC-2)
        GeneratedDungeon first = DungeonTestData.Generate(new Seed(seedValue));
        GeneratedDungeon second = DungeonTestData.Generate(new Seed(seedValue));

        // Assert: the id is what Reward receives when the chest opens, so it must not move.
        for (int floor = 0; floor < first.Floors.Count; floor++)
        {
            Items(second.Floors[floor]).Should().Equal(Items(first.Floors[floor]));
        }
    }

    private static List<DungeonElement> Items(DungeonFloor floor) =>
        [.. floor.Elements.Where(element => element.Type == ElementType.Item)];
}
