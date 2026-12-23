using System.Numerics;
using Rado.Sim;
using Xunit;

namespace Rado.Sim.Tests;

public class KitchenTests
{
    static World Aboard(int seed, Recipe what, float x = 1.2f)
    {
        var w = Rich.Deck(seed, 4);
        w.Fauna.Animals.Clear();
        Assert.True(w.Craft(what, new Vector3(x, 0, 0)));
        w.StagePlayer(new(x - 0.9f, 0, 0));
        w.Step(new Intents(false, Vector2.UnitX, LookY: -0.5f));
        return w;
    }

    [Fact]
    public void What_is_in_the_hand_is_planted_first()
    {
        var w = Aboard(1, Recipe.Plot);
        Assert.Equal(Item.Potato, w.NextFor(Station.Plot));
        w.Inventory.Add(Item.Beet);
        Assert.True(w.Inventory.Grab(Item.Beet));
        Assert.Equal(Item.Beet, w.NextFor(Station.Plot));
        Assert.True(w.Use());
        var bed = w.Raft.All(Station.Plot).Single();
        Assert.Equal(new Item?[] { Item.Beet, null, null }, bed.Jobs.Select(j => j.What));
    }

    [Fact]
    public void A_large_bed_grows_three_plants_apart()
    {
        var w = Aboard(2, Recipe.Plot);
        var bed = w.Raft.All(Station.Plot).Single();
        Assert.True(w.Use());
        Rich.Run(w, 30, Rich.Idle);
        w.Fauna.RaidIn = 9999;
        Assert.True(w.Use()); Assert.True(w.Use());
        Assert.False(w.Use());
        float wait = bed.Jobs[0].Left;
        Assert.True(bed.Jobs[2].Left > wait + 20);
        bed.Jobs[0].Left = 0.01f;
        w.Step(new Intents(false, Vector2.UnitX, LookY: -0.5f));
        int had = w.Inventory[Item.Potato];
        Assert.True(w.Use());
        Assert.Equal(had + 3, w.Inventory[Item.Potato]);
        Assert.Equal(2, bed.Jobs.Count(j => j.Busy));
    }

    [Fact]
    public void A_dish_simmers_in_the_pot_and_does_good_for_a_while()
    {
        var w = Aboard(3, Recipe.Pot);
        w.Inventory.TryTake([(Item.Bottle, w.Inventory[Item.Bottle])]);
        int potatoes = w.Inventory[Item.Potato];
        Assert.True(w.Use());
        Assert.Contains(w.Events, e => e.Kind == GameEventKind.PotOpened);
        Assert.True(w.Craft(Recipe.GardenSoup));
        Assert.Equal(potatoes - 2, w.Inventory[Item.Potato]);
        Assert.Equal(1, w.Inventory[Item.Bottle]); // the water went in, not its bottle
        Assert.Null(w.FreePot);
        Assert.False(w.Craft(Recipe.FishStew));
        Assert.Contains(w.Events, e => e.Kind == GameEventKind.NoPot);
        int soups = w.Inventory[Item.GardenSoup];
        Assert.False(w.Use());
        Rich.Run(w, 41, new Intents(false, Vector2.UnitX, LookY: -0.5f));
        Assert.True(w.Use());
        Assert.Equal(soups + 1, w.Inventory[Item.GardenSoup]);
        (w.Survival.Hunger, w.Survival.Thirst) = (20, 20);
        Assert.True(w.Serve(Item.GardenSoup));
        Assert.Equal((80, 50), (w.Survival.Hunger, w.Survival.Thirst));
        Assert.Equal(Perk.Full, w.Survival.Perk);
        Rich.Run(w, 60, Rich.Idle);
        Assert.Equal(80 - 60 * Survival.HungerPerSecond * 0.5f, w.Survival.Hunger, 0.05f);
        Assert.Equal((Perk.Full, 240), (new World(SaveData.FromJson(w.Save().ToJson())).Survival.Perk, MathF.Round(w.Survival.PerkLeft)));
        w.Survival.PerkLeft = 0.01f;
        Rich.Run(w, 1, Rich.Idle);
        Assert.Equal(Perk.None, w.Survival.Perk);
    }

    [Fact]
    public void Every_dish_is_a_better_meal_than_its_ingredients_and_has_its_perk()
    {
        foreach (var r in Enum.GetValues<Recipe>().Where(r => Recipes.Page(r) == Craftbook.Cooking))
        {
            var dish = Recipes.Makes(r)!.Value.item;
            Assert.NotEqual(Perk.None, Recipes.PerkOf(dish));
            float raw = Recipes.Cost(r).Sum(c => (Recipes.Meal(c.item)?.hunger ?? 0) * c.n);
            Assert.True(Recipes.Meal(dish)!.Value.hunger >= raw * 0.7f, $"{dish}: {raw}");
        }
        var w = Rich.Player(4);
        float before = w.BreathSeconds;
        Assert.True(w.Serve(Item.FishStew));
        Assert.True(w.BreathSeconds > before * 1.5f);
    }

    static int Raid(World w, float seconds)
    {
        w.Fauna.Animals.Clear();
        int eaten = 0;
        for (int k = 0; k < seconds * 60; k++)
        {
            w.Fauna.RaidIn = MathF.Min(w.Fauna.RaidIn, 1);
            foreach (var a in w.Fauna.Animals) if (a.Kind == AnimalKind.Gull && a.State == AnimalState.Circle) a.Timer = MathF.Min(a.Timer, 2);
            w.Step(Rich.Idle);
            while (w.Events.TryDequeue(out var e)) if (e.Kind == GameEventKind.GullAteCrop) eaten++;
        }
        return eaten;
    }

    [Fact]
    public void Gulls_raid_the_beds_unless_someone_or_a_scarecrow_is_there()
    {
        World Garden(bool scarecrow, float x)
        {
            var w = Rich.Deck(5, 6);
            Assert.True(w.Craft(Recipe.Plot, new Vector3(7.4f, 0, 0)));
            foreach (var j in w.Raft.All(Station.Plot).Single().Jobs) j.Start(Item.Potato, 9999);
            if (scarecrow) Assert.True(w.Craft(Recipe.Scarecrow, new Vector3(5.5f, 0, 0)));
            w.StagePlayer(new(x, 0, 0));
            return w;
        }
        Assert.InRange(Raid(Garden(false, 0), 100), 1, 3);
        Assert.Equal(0, Raid(Garden(false, 6.4f), 60)); // shooed
        Assert.Equal(0, Raid(Garden(true, 0), 60));
    }
}
