namespace SupernaturalExpanded.Journal
{
    using System;
    using System.Collections.Generic;
    using Sims3.Gameplay.Utilities;
    using Sims3.SimIFace;
    using Sims3.UI.Hud;

    internal sealed class EnchantmentRecipe
    {
        internal readonly string Id;
        internal readonly int Tier;
        internal readonly bool Household;
        internal readonly string[] IngredientIds;
        internal int Uses = -1;
        internal bool NeedsRepairable;

        internal EnchantmentRecipe(string id, int tier, bool household, params string[] ingredientIds)
        {
            Id = id;
            Tier = tier;
            Household = household;
            IngredientIds = ingredientIds;
        }

        internal EnchantmentRecipe Limited(int uses) { Uses = uses; return this; }
        internal EnchantmentRecipe Repairable() { NeedsRepairable = true; return this; }
        internal bool IsInfusion { get { return Id.EndsWith("_infused_emotions", StringComparison.Ordinal); } }
    }

    // Committed Tinker perks; the UnlockAllPerks cheat counts as owning every one of them.
    internal static class TinkerPerks
    {
        internal const string OddJobs = "Spellbinding", DustBunnies = "FairyDust", TwiceCharmed = "MasterCraftsman",
            StrawIntoGold = "GreaterEnchantment", MadeToLast = "LivingMagic", Heirlooms = "Masterwork";

        internal static bool Owns(PerkRecord perks, string key)
        {
            return perks != null && (perks.Unrestricted || perks.TierOf(key) > 0);
        }
    }

    // Recipe definitions shared by research, the Grimoire and crafting.
    internal static class EnchantmentCatalog
    {
        internal static readonly EnchantmentRecipe[] Recipes = {
            new EnchantmentRecipe("household_infused_emotions", 0, true, "any_gem_dust"),
            new EnchantmentRecipe("household_tears_of_a_clown", 1, true, "tragic_clownfish", "smoky_quartz"),
            new EnchantmentRecipe("household_be_our_guest", 1, true, "honey", "red_valerian_root"),
            new EnchantmentRecipe("household_green_fingers", 1, true, "emerald", "ladybug"),
            new EnchantmentRecipe("household_playing_with_fire", 2, true, "ruby", "ghost_chili", "flame_fruit"),
            new EnchantmentRecipe("household_good_as_new", 2, true, "iron", "beeswax"),
            new EnchantmentRecipe("household_bad_company", 2, true, "mandrake_root", "smoky_quartz", "red_toadstools"),
            new EnchantmentRecipe("household_bottomless_well", 3, true, "luminorious_gem", "glow_orbs", "luminous_salamander"),
            new EnchantmentRecipe("household_restless_spirits", 3, true, "deathfish", "smoky_quartz", "mycenas"),
            new EnchantmentRecipe("household_occultists_bane", 4, true, "iron", "plutonium", "moonstone", "fairy_dust"),
            new EnchantmentRecipe("inventory_good_fortune", 0, false, "ladybug"),
            new EnchantmentRecipe("inventory_infused_emotions", 0, false, "any_gem_dust"),
            new EnchantmentRecipe("inventory_steady_hands", 0, false, "iron"),
            new EnchantmentRecipe("inventory_head_turner", 1, false, "royal_purple_butterfly", "honey"),
            new EnchantmentRecipe("inventory_misfortune", 1, false, "smoky_quartz", "red_toadstools"),
            new EnchantmentRecipe("inventory_picture_of_health", 1, false, "red_valerian_root", "garlic"),
            new EnchantmentRecipe("inventory_quick_study", 1, false, "blue_topaz", "spotlight_mushrooms"),
            new EnchantmentRecipe("inventory_tidebound", 1, false, "blue_topaz", "water_beetle"),
            new EnchantmentRecipe("inventory_focus", 2, false, "tanzanite", "blue_topaz"),
            new EnchantmentRecipe("inventory_homeward", 2, false, "iron", "silver", "tiny_space_rock"),
            new EnchantmentRecipe("inventory_looking_lively", 2, false, "bloodstone", "black_goldfish", "white_caps"),
            new EnchantmentRecipe("inventory_steadiness", 2, false, "silver", "beeswax", "red_valerian_root"),
            new EnchantmentRecipe("inventory_vigor", 2, false, "bloodstone", "stag_beetle", "red_valerian_root"),
            new EnchantmentRecipe("inventory_wellspring", 2, false, "glow_orbs", "luminous_salamander"),
            new EnchantmentRecipe("inventory_better_together", 3, false, "luminorious_gem", "moonstone", "beeswax"),
            new EnchantmentRecipe("inventory_daywalker", 3, false, "sunstone", "bloodstone", "vampire_fish"),
            new EnchantmentRecipe("inventory_dream_big", 3, false, "rainbow_gem", "gold", "spotlight_mushrooms"),
            new EnchantmentRecipe("inventory_moonbound", 3, false, "moonstone", "silver", "wolfsbane_flower"),
            new EnchantmentRecipe("inventory_second_chance", 4, false, "life_fruit", "pink_diamond", "fairy_dust"),
            new EnchantmentRecipe("inventory_hex_proof", 4, false, "diamond", "moonstone", "wolfsbane_flower", "fairy_dust"),
        };
        private static readonly string[] Tiers = { "Novice", "Apprentice", "Adept", "Master", "Legendary" };
        private static readonly float[] Costs = { 10f, 20f, 30f, 50f };
        private static readonly float[] Days = { 3f, 5f, 7f };
        internal const long Lifetime = -1L;
        internal const long Permanent = -2L;

        // Recipes whose promised effect is not implemented yet stay researchable but cannot be cast.
        private static readonly string[] Pending = {
            "household_tears_of_a_clown", "household_playing_with_fire", "household_restless_spirits",
            "inventory_steady_hands", "inventory_vigor", "inventory_better_together", "inventory_moonbound"
        };

        private static readonly Dictionary<string, EnchantmentRecipe> ById = new Dictionary<string, EnchantmentRecipe>(StringComparer.Ordinal);

        static EnchantmentCatalog()
        {
            foreach (EnchantmentRecipe recipe in Recipes) ById.Add(recipe.Id, recipe);
            Find("household_good_as_new").Repairable();
            Find("inventory_second_chance").Limited(1);
        }

        internal static EnchantmentRecipe Find(string id)
        {
            EnchantmentRecipe recipe;
            return id != null && ById.TryGetValue(id, out recipe) ? recipe : null;
        }

        internal static bool Implemented(EnchantmentRecipe recipe)
        {
            return recipe != null && Array.IndexOf(Pending, recipe.Id) < 0;
        }

        // Legendary recipes take the whole current maximum, like other full-reserve Fairy powers.
        internal static float BaseCost(int tier) { return tier >= 4 ? -1f : Costs[Math.Max(0, tier)]; }

        // Enchantment tiers read I-V like every other Grimoire tier; they are independent of Fairy proficiency ranks.
        internal static string TierName(int tier)
        {
            return OverviewProviders.GetRomanNumeral(tier + 1);
        }

        internal static int UnlockedTier(PerkRecord perks)
        {
            if (!TinkerPerks.Owns(perks, TinkerPerks.OddJobs)) return -1;
            if (TinkerPerks.Owns(perks, TinkerPerks.Heirlooms)) return 4;
            if (TinkerPerks.Owns(perks, TinkerPerks.MadeToLast)) return 3;
            if (TinkerPerks.Owns(perks, TinkerPerks.StrawIntoGold)) return 2;
            if (TinkerPerks.Owns(perks, TinkerPerks.DustBunnies) || TinkerPerks.Owns(perks, TinkerPerks.TwiceCharmed)) return 1;
            return 0;
        }

        // The duration tier shown in the Grimoire and applied when a cast completes.
        internal static int DurationTier(EnchantmentRecipe recipe, PerkRecord perks)
        {
            if (recipe.Tier >= 4 || TinkerPerks.Owns(perks, TinkerPerks.Heirlooms)) return 4;
            if (recipe.Tier >= 3 || TinkerPerks.Owns(perks, TinkerPerks.MadeToLast)) return 3;
            return recipe.Tier;
        }

        internal static string DurationText(EnchantmentRecipe recipe, PerkRecord perks)
        {
            return JournalText.Get("Arcana.Journal.Grimoire.Enchantment.Duration." + Tiers[DurationTier(recipe, perks)]);
        }

        internal static long Expiry(EnchantmentRecipe recipe, PerkRecord perks, long now)
        {
            int tier = DurationTier(recipe, perks);
            if (tier >= 4) return Permanent;
            if (tier == 3) return Lifetime;
            return now + SimClock.ConvertToTicks(Days[tier] * 24f, TimeUnit.Hours);
        }

        internal static List<GrimoireEntry> Entries(SimIdentity identity)
        {
            List<GrimoireEntry> result = new List<GrimoireEntry>();
            if (identity == null || OccultAssetData.Primary(identity.Occults) != OccultTypes.Fairy) return result;
            PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(identity.SimDescriptionId);
            IngredientInventory inventory = IngredientInventory.Read(identity.Description == null ? null : identity.Description.CreatedSim);
            SpellKnowledgeSkill learned = SpellKnowledge.Read(identity.Description, false);
            for (int i = 0; i < Recipes.Length; i++)
            {
                EnchantmentRecipe recipe = Recipes[i];
                bool known = learned != null && learned.KnowsEnchantment(recipe.Id);
                string prefix = "Arcana.Enchantment." + recipe.Id;
                string duration = DurationText(recipe, perks);
                string description = JournalText.Get(prefix + ".Description") + "\n\n"
                    + JournalText.Format("Arcana.Journal.Grimoire.Enchantment.Effect", JournalText.Get(prefix + ".Effect"));
                if (recipe.Tier == 4) description += " " + JournalText.Get("Arcana.Journal.Grimoire.Enchantment.FullPower");
                if (!Implemented(recipe)) description = JournalText.Get("Arcana.Enchant.Reason.Pending") + "\n\n" + description;
                if (!known) description = JournalText.Get("Arcana.Enchant.Reason.Unknown") + "\n\n" + description;
                float cost = recipe.Tier < 4 ? Costs[recipe.Tier] : float.NaN;
                if (recipe.Tier == 4 && identity.Description != null && identity.Description.CreatedSim != null)
                    cost = MagicCasters.ReadRules(identity.Description.CreatedSim).Capacity;
                GrimoireEntry entry = new GrimoireEntry(recipe.Id, JournalText.Get(prefix + ".Name"),
                    TierName(recipe.Tier), recipe.Tier, cost, description);
                entry.ObjectType = JournalText.Get("Arcana.Journal.Grimoire.Type." + (recipe.Household ? "Household" : "Inventory"));
                entry.Ingredients = inventory.For(recipe.IngredientIds);
                entry.Duration = duration;
                entry.TierAvailable = recipe.Tier <= UnlockedTier(perks) && known && Implemented(recipe);
                entry.Permanent = DurationTier(recipe, perks) == 4;
                entry.Requirement = description + "\n\n"
                    + JournalText.Format("Arcana.Journal.Grimoire.Enchantment.Duration", entry.Duration) + "\n\n"
                    + JournalText.Format("Arcana.Journal.Grimoire.Enchantment.Ingredients", JournalText.Get(prefix + ".Ingredients"));
                result.Add(entry);
            }
            return result;
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using System.Collections.Generic;
    using Sims3.Gameplay.Actors;
    using Sims3.UI.Hud;

    internal static class EnchantmentResearchRules
    {
        internal static bool Discoverable(int recipeTier, int unlockedTier, bool known)
        {
            return !known && recipeTier >= 0 && recipeTier <= 4 && recipeTier <= unlockedTier;
        }
    }

    internal static class EnchantmentKnowledge
    {
        internal static bool IsFairy(Sim actor)
        {
            return actor != null && actor.SimDescription != null && MagicCasters.HasOccult(actor, OccultTypes.Fairy);
        }

        internal static bool CanResearch(Sim actor)
        {
            if (!IsFairy(actor)) return false;
            PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(actor.SimDescription.SimDescriptionId);
            return EnchantmentCatalog.UnlockedTier(perks) >= 0;
        }

        internal static List<EnchantmentRecipe> Eligible(Sim actor)
        {
            List<EnchantmentRecipe> result = new List<EnchantmentRecipe>();
            if (!IsFairy(actor)) return result;
            PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(actor.SimDescription.SimDescriptionId);
            int tier = EnchantmentCatalog.UnlockedTier(perks);
            SpellKnowledgeSkill learned = SpellKnowledge.Read(actor.SimDescription, false);
            foreach (EnchantmentRecipe recipe in EnchantmentCatalog.Recipes)
                if (EnchantmentResearchRules.Discoverable(recipe.Tier, tier,
                    learned != null && learned.KnowsEnchantment(recipe.Id))) result.Add(recipe);
            return result;
        }

        internal static bool Learn(Sim actor, EnchantmentRecipe recipe)
        {
            if (recipe == null || !CanResearch(actor)) return false;
            // Re-check committed tier access when the discovery finishes, including queued research.
            if (!Eligible(actor).Contains(recipe)) return false;
            SpellKnowledgeSkill data = SpellKnowledge.Read(actor.SimDescription, true);
            if (data == null || !data.LearnEnchantment(recipe.Id)) return false;
            SpellKnowledge.RaiseChanged(actor);
            return true;
        }

        internal static int UnlockAll(Sim actor)
        {
            if (!IsFairy(actor)) return -1;
            SpellKnowledgeSkill data = SpellKnowledge.Read(actor.SimDescription, true);
            if (data == null) return -1;
            int count = 0;
            foreach (EnchantmentRecipe recipe in EnchantmentCatalog.Recipes)
                if (data.LearnEnchantment(recipe.Id)) count++;
            SpellKnowledge.RaiseChanged(actor);
            return count;
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using Sims3.Gameplay.Actors;
    using Sims3.Gameplay.Autonomy;
    using Sims3.Gameplay.Utilities;
    using Sims3.SimIFace;
    using Sims3.UI.Hud;
    using Sims3.Gameplay.Interactions;
    using Sims3.Gameplay.Objects.Alchemy;

    public sealed class ResearchEnchantments : StudySpells
    {
        public new static readonly InteractionDefinition Singleton = new Definition();
        protected override bool ResearchesEnchantments { get { return true; } }

        public new sealed class Definition : InteractionDefinition<Sim, AlchemyStation, ResearchEnchantments>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            protected override string GetInteractionName(Sim actor, AlchemyStation target, InteractionObjectPair pair)
            {
                return JournalText.Get("Arcana.Station.ResearchEnchantments");
            }

            protected override bool Test(Sim actor, AlchemyStation target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || !EnchantmentKnowledge.CanResearch(actor)) return false;
                if (EnchantmentKnowledge.Eligible(actor).Count == 0)
                {
                    tooltip = delegate { return JournalText.Get("Arcana.EnchantmentResearch.NoEligible"); };
                    return false;
                }
                return true;
            }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Text;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Objects.Fishing;
    using global::Sims3.Gameplay.Objects.FoodObjects;
    using global::Sims3.Gameplay.Objects.Insect;
    using global::Sims3.Gameplay.Objects.Miscellaneous;
    using global::Sims3.Gameplay.Objects.Spawners;
    using global::Sims3.SimIFace;

    internal sealed class IngredientRule
    {
        internal readonly string Id, Kind;
        internal readonly string[] NativeKeys;
        internal IngredientRule(string id, string kind, params string[] nativeKeys)
        { Id = id; Kind = kind; NativeKeys = nativeKeys; }
    }

    internal static class IngredientMatchRules
    {
        internal static bool Matches(IngredientRule rule, string kind, string nativeKey)
        {
            if (rule == null || kind != rule.Kind) return false;
            foreach (string key in rule.NativeKeys)
                if (key == "*" || Normalize(key) == Normalize(nativeKey)) return true;
            return false;
        }

        private static string Normalize(string value)
        {
            StringBuilder result = new StringBuilder();
            if (value != null) foreach (char c in value) if (char.IsLetterOrDigit(c)) result.Append(char.ToLowerInvariant(c));
            return result.ToString();
        }
    }

    internal static class IngredientCatalog
    {
        internal static readonly IngredientRule[] All = {
            new IngredientRule("any_gem_dust", "gemdust", "*"),
            new IngredientRule("tragic_clownfish", "fish", "TragicClownfish"),
            new IngredientRule("smoky_quartz", "rock", "Smoky"),
            new IngredientRule("honey", "ingredient", "Honey"),
            new IngredientRule("red_valerian_root", "ingredient", "Valerian", "RedValerian", "RedValerianRoot"),
            new IngredientRule("emerald", "rock", "Emerald"),
            new IngredientRule("ladybug", "insect", "BeetleLady"),
            new IngredientRule("ruby", "rock", "Ruby"),
            new IngredientRule("ghost_chili", "ingredient", "GhostChili", "Chili"),
            new IngredientRule("flame_fruit", "ingredient", "FlameFruit"),
            new IngredientRule("iron", "rock", "Iron"),
            new IngredientRule("beeswax", "ingredient", "BeesWax"),
            new IngredientRule("mandrake_root", "ingredient", "Mandrake", "MandrakeRoot"),
            new IngredientRule("red_toadstools", "ingredient", "Toadstools", "RedToadstools", "RedToadstool", "MushroomRedToadstool"),
            new IngredientRule("luminorious_gem", "rock", "Crazy"),
            new IngredientRule("glow_orbs", "ingredient", "GlowOrbs", "GlowOrb", "MushroomGlowOrb"),
            new IngredientRule("luminous_salamander", "fish", "LuminousSalamander"),
            new IngredientRule("deathfish", "fish", "Deathfish"),
            new IngredientRule("mycenas", "ingredient", "Mycenas", "Mycena", "MushroomMycena"),
            new IngredientRule("plutonium", "rock", "Plutonium"),
            new IngredientRule("moonstone", "rock", "Moonstone"),
            new IngredientRule("fairy_dust", "fairydust", "*"),
            new IngredientRule("royal_purple_butterfly", "insect", "ButterflyPurple"),
            new IngredientRule("garlic", "ingredient", "Garlic"),
            new IngredientRule("blue_topaz", "rock", "Aqua"),
            new IngredientRule("spotlight_mushrooms", "ingredient", "Spotlight", "SpotlightMushroom", "SpotlightMushrooms", "MushroomSpotlight"),
            new IngredientRule("water_beetle", "insect", "BeetleWater"),
            new IngredientRule("tanzanite", "rock", "Tanzanite"),
            new IngredientRule("silver", "rock", "Silver"),
            new IngredientRule("tiny_space_rock", "rock", "SpaceRockSmall"),
            new IngredientRule("bloodstone", "rock", "Bloodstone"),
            new IngredientRule("black_goldfish", "fish", "BlackGoldfish"),
            new IngredientRule("white_caps", "ingredient", "WhiteCaps", "WhiteCap", "MushroomWhiteCap"),
            new IngredientRule("stag_beetle", "insect", "BeetleStag"),
            new IngredientRule("sunstone", "rock", "Sunstone"),
            new IngredientRule("vampire_fish", "fish", "VampireFish"),
            new IngredientRule("rainbow_gem", "rock", "Rainbow"),
            new IngredientRule("gold", "rock", "Gold"),
            new IngredientRule("wolfsbane_flower", "ingredient", "Wolfsbane", "WolfsbaneFlower"),
            new IngredientRule("life_fruit", "ingredient", "LifeFruit"),
            new IngredientRule("pink_diamond", "rock", "Pink"),
            new IngredientRule("diamond", "rock", "Diamond"),
        };

        internal static IngredientRule Find(string id)
        {
            foreach (IngredientRule rule in All) if (rule.Id == id) return rule;
            return null;
        }
    }

    internal sealed class GrimoireIngredient
    {
        internal readonly string Id, Name;
        internal readonly bool Owned;
        internal GrimoireIngredient(string id, string name, bool owned) { Id = id; Name = name; Owned = owned; }
    }

    internal sealed class IngredientInventory
    {
        private sealed class Item
        {
            internal readonly string Kind, Key;
            internal readonly GameObject Source;
            internal Item(string kind, string key) : this(kind, key, null) { }
            internal Item(string kind, string key, GameObject source) { Kind = kind; Key = key; Source = source; }
        }
        private readonly List<Item> items = new List<Item>();
        private readonly Dictionary<string, bool> ownership = new Dictionary<string, bool>();

        internal static IngredientInventory Read(Sim actor)
        {
            return Read(actor, null);
        }

        // Enchanted objects and the object being enchanted are never offered as ingredients.
        internal static IngredientInventory Read(Sim actor, GameObject exclude)
        {
            IngredientInventory result = new IngredientInventory();
            if (actor == null || actor.Inventory == null) return result;
            // FindAll enumerates personal inventory stacks. Household and nested container inventories are excluded.
            foreach (GameObject item in actor.Inventory.FindAll<GameObject>(false))
            {
                if (item == null || item.HasBeenDestroyed || item == exclude || EnchantmentRuntime.IsEnchanted(item)) continue;
                Item classified = Classify(item);
                if (classified != null) result.items.Add(classified);
            }
            return result;
        }

        private static Item Classify(GameObject item)
        {
            if (item == null || item.HasBeenDestroyed) return null;
            Gem gem = item as Gem;
            RockGemMetalBase rock = item as RockGemMetalBase;
            Fish fish = item as Fish;
            Terrarium insect = item as Terrarium;
            Ingredient food = item as Ingredient;
            if (gem != null && string.Equals(gem.CutName, "Gemdust", StringComparison.OrdinalIgnoreCase))
                return new Item("gemdust", "Gemdust", item);
            else if (rock != null) return new Item("rock", rock.Guid.ToString(), item);
            else if (fish != null) return new Item("fish", fish.Type.ToString(), item);
            else if (insect != null) return new Item("insect", insect.InsectType.ToString(), item);
            else if (item is FairyDust) return new Item("fairydust", "FairyDust", item);
            else if (food != null && !food.IsSeed) return new Item("ingredient", food.Key, item);
            return null;
        }

        internal static bool MatchesObject(IngredientRule rule, GameObject obj)
        {
            Item item = Classify(obj);
            return item != null && IngredientMatchRules.Matches(rule, item.Kind, item.Key);
        }

        internal int CountOf(string id)
        {
            IngredientRule rule = IngredientCatalog.Find(id);
            int count = 0;
            foreach (Item item in items) if (IngredientMatchRules.Matches(rule, item.Kind, item.Key)) count++;
            return count;
        }

        // One distinct carried object per listed ingredient, or null when any is missing.
        internal List<GameObject> Pick(string[] ids)
        {
            List<GameObject> picked = new List<GameObject>();
            foreach (string id in ids ?? new string[0])
            {
                IngredientRule rule = IngredientCatalog.Find(id);
                GameObject found = null;
                foreach (Item item in items)
                    if (item.Source != null && !picked.Contains(item.Source) && IngredientMatchRules.Matches(rule, item.Kind, item.Key))
                    { found = item.Source; break; }
                if (found == null) return null;
                picked.Add(found);
            }
            return picked;
        }

        internal GrimoireIngredient[] For(string[] ids)
        {
            GrimoireIngredient[] result = new GrimoireIngredient[ids == null ? 0 : ids.Length];
            for (int i = 0; i < result.Length; i++)
            {
                bool owned;
                if (!ownership.TryGetValue(ids[i], out owned))
                {
                    IngredientRule rule = IngredientCatalog.Find(ids[i]);
                    owned = false;
                    foreach (Item item in items) if (IngredientMatchRules.Matches(rule, item.Kind, item.Key)) { owned = true; break; }
                    ownership[ids[i]] = owned;
                }
                result[i] = new GrimoireIngredient(ids[i], JournalText.Get("Arcana.Ingredient." + ids[i] + ".Name"), owned);
            }
            return result;
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Objects.FoodObjects;
    using global::Sims3.Gameplay.Objects.Fishing;
    using global::Sims3.Gameplay.Objects.Insect;
    using global::Sims3.Gameplay.Objects.Miscellaneous;
    using global::Sims3.Gameplay.Objects.Spawners;
    using global::Sims3.Gameplay.Objects.Arcana;

    [Flags]
    internal enum EnchantmentTargetKind { None = 0, Household = 1, Trinket = 2, Both = 3, Relic = 4, RepairOnly = 8 }

    // Cache only immutable CLR type information. Ownership, placement and repairability are live checks.
    internal static class EnchantmentTargets
    {
        private static readonly Dictionary<Type, EnchantmentTargetKind> Cache = new Dictionary<Type, EnchantmentTargetKind>();
        private static readonly string[] Forbidden = { "RabbitHole", "StoreFront", "Storefront", "ShellBuilding", "BuildingShell", "Door", "Window", "Archway", "Keystone", "QuestItem", "OpportunityItem", "ImaginaryFriend", "GenieLamp", "MagicHands", "Grimoire", "Spawner", "Controller", "Scrap", "Potion", "Elixir", "Food", "Drink", "Seed", "Harvestable", "GardeningPlant", "Vehicle", "Car", "Boat", "Bicycle", "Homework", "Newspaper", "Bill", "Trash", "Rug", "Curtain", "SculptingStation", "InventingWorkbench", "JewelryStation", "GlassBlowingStation", "SculptureFrozenSim", "SimSculptureBase", "Easel", "AlchemyStation", "MagicWardrobe", "Register", "CashRegister", "WorkBench", "InventingStation" };
        private static readonly string[] Relics = { "Relic", "RelicBase", "CollectableRelic", "CollectibleRelic", "TrashRelic", "AncientRelic" };
        private static readonly string[] Display = { "Painting", "PaintingWall", "WallArt", "Sculpture", "SculptureBase", "SculptureFloor", "SculptureTable", "SculptureWall", "SculptureClutter", "SculpturePlant", "SculptureCrafted", "CraftedSculpture", "SculptureCraftedBase", "EaselCanvas", "EaselCanvasFrame", "Mirror", "MirrorBase", "Candle", "IncenseHolder", "IncenseBurner", "DecorativeClock", "ClockWall", "ClockMantle", "MagicGnome", "MagicGnomeBase", "MagicalGnome", "MysteriousMrGnome", "Vase", "Pottery", "Statue", "Figurine" };
        // Only real portable keepsakes and instruments; books can be returned to a bookshelf.
        private static readonly string[] Portable = { "Guitar", "ElectricGuitar", "BassGuitar" };
        private static readonly string[] Both = { "SeaShell", "Seashell", "TeddyBear", "StuffedBear", "StuffedAnimal", "BearInTutu", "MusicBox", "SnowGlobe", "Widget", "InventionWidget", "InventedWidget", "InventionToy", "InventedToy", "MechanicalToy", "WindUpToy", "CollectibleFigurine", "CollectableFigurine" };
        private static readonly string[] Photos = { "Photograph", "Photo", "PhotoObject", "GreetingCardPhotoBooth" };
        private static bool OneOf(string name, string[] values) { return Array.IndexOf(values, name) >= 0; }
        private static bool Starts(string name, string prefix) { return name.StartsWith(prefix, StringComparison.Ordinal); }
        private static bool Has(string name, string part) { return name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0; }

        private static readonly string[] ArchitectureWords = { "StoreFront", "Storefront", "Billboard", "Awning", "Archway", "ArchBroken", "Arches", "Facade", "Building", "Roof", "Stairs", "Pillar", "Column", "StreetSign", "Traffic", "RoadSign", "Fence", "Bridge", "Window", "Door", "ShellBuilding", "SandwichBoard", "Rug", "Curtain" };
        private static bool Architecture(string name)
        {
            foreach (string word in ArchitectureWords)
                if (Has(name, word)) return true;
            return false;
        }

        private static bool Blocked(string n)
        {
            return OneOf(n, Forbidden) || Starts(n, "Book") || Has(n, "Umbrella") || Has(n, "Parasol") || Architecture(n) || Starts(n, "RabbitHole") || Starts(n, "Keystone")
                || Starts(n, "ImaginaryFriend") || Starts(n, "GenieLamp") || Starts(n, "OpportunityItem")
                || Starts(n, "QuestItem") || Starts(n, "Vehicle") || Starts(n, "CarVehicle")
                || Starts(n, "Spawner") || Starts(n, "Grimoire") || Starts(n, "Potion") || Starts(n, "Elixir")
                || Starts(n, "Homework") || Starts(n, "SculptureFrozenSim");
        }

        internal static EnchantmentTargetKind Classify(Type type)
        {
            EnchantmentTargetKind result;
            if (Cache.TryGetValue(type, out result)) return result;
            result = ClassifyUncached(type);
            Cache[type] = result;
            return result;
        }

        private static EnchantmentTargetKind ClassifyUncached(Type type)
        {
            EnchantmentTargetKind result = EnchantmentTargetKind.None;
            for (Type t = type; t != null; t = t.BaseType)
            {
                string n = t.Name, ns = t.Namespace ?? string.Empty;
                if (Blocked(n) || Has(n, "Jewelry") || Has(n, "Jewellery") || Has(ns, "Jewelry") || Has(ns, "Jewellery")) return EnchantmentTargetKind.None;
                // Real WA artifacts have a dedicated native type or a native SculptureRelic mimic.
                if (Starts(ns, "Sims3.Gameplay.") && (OneOf(n, Relics) || (ns == "Sims3.Gameplay.Objects.Decorations.Mimics" && Starts(n, "SculptureRelic")))) result |= EnchantmentTargetKind.Both | EnchantmentTargetKind.Relic;
                if (ns != "Sims3.Gameplay.Objects" && !Starts(ns, "Sims3.Gameplay.Objects.")) continue;
                if (OneOf(n, Display) || OneOf(n, Photos)) result |= EnchantmentTargetKind.Household;
                // Good as New is the only exception for ordinary functional household objects.
                if (Starts(ns, "Sims3.Gameplay.Objects.Appliances") || Starts(ns, "Sims3.Gameplay.Objects.Electronics")
                    || Starts(ns, "Sims3.Gameplay.Objects.Plumbing") || Starts(ns, "Sims3.Gameplay.Objects.Lighting")
                    || Starts(ns, "Sims3.Gameplay.Objects.Beds") || Starts(ns, "Sims3.Gameplay.Objects.Seating")
                    || Starts(ns, "Sims3.Gameplay.Objects.Tables") || Starts(ns, "Sims3.Gameplay.Objects.Counters")) result |= EnchantmentTargetKind.RepairOnly;
                if (ns == "Sims3.Gameplay.Objects.HobbiesSkills" && OneOf(n, Portable)) result |= EnchantmentTargetKind.Trinket;
                if (OneOf(n, Both)) result |= EnchantmentTargetKind.Both;
                if (ns == "Sims3.Gameplay.Objects.Decorations.Mimics" && (Starts(n, "PaintingWall") || Starts(n, "SculptureFloor") || Starts(n, "SculptureTable") || Starts(n, "SculptureWall") || Starts(n, "SculpturePlant") || Starts(n, "SculptureClutter"))) result |= EnchantmentTargetKind.Household;
                if (ns == "Sims3.Gameplay.Objects.HobbiesSkills.Inventing" && (n == "Widget" || n == "WindUpToy")) result |= EnchantmentTargetKind.Both;
                if (ns == "Sims3.Gameplay.Objects.Toys" && n == "CraftedToyBoxToy") result |= EnchantmentTargetKind.Both;
            }
            foreach (Type i in type.GetInterfaces())
            {
                if (i.FullName == "Sims3.Gameplay.Interfaces.ISeaShell" || i.FullName == "Sims3.Gameplay.Interfaces.IStuffedAnimal") result |= EnchantmentTargetKind.Both;
                if (i.FullName == "Sims3.Gameplay.Interfaces.ICollectableRelic") result |= EnchantmentTargetKind.Both | EnchantmentTargetKind.Relic;
                if (i.FullName == "Sims3.Gameplay.Interfaces.IGuitar" || i.FullName == "Sims3.Gameplay.Interfaces.IBassGuitar") result |= EnchantmentTargetKind.Trinket;
                if (i.FullName == "Sims3.Gameplay.Interfaces.ISculpture") result |= EnchantmentTargetKind.Household;
                if (i.FullName == "Sims3.Gameplay.Interfaces.IRug" || i.FullName == "Sims3.Gameplay.Interfaces.IRabbitHole") return EnchantmentTargetKind.None;
            }
            return result;
        }

        internal static bool Safe(GameObject obj)
        {
            return obj != null && !obj.HasBeenDestroyed && !(obj is Sim) && !(obj is Lot) && !(obj is Sims3.Gameplay.Core.Terrain)
                && !(obj is Sims3.Gameplay.Objects.Fire) && !(obj is FairyDust) && !(obj is Ingredient) && !(obj is Fish)
                && !(obj is Terrarium) && !(obj is RockGemMetalBase) && !(obj is GrandioseGrimoire);
        }
        internal static EnchantmentTargetKind Of(GameObject obj)
        {
            if (!Safe(obj)) return EnchantmentTargetKind.None;
            return Classify(obj.GetType());
        }
        internal static bool Relic(GameObject obj) { return (Of(obj) & EnchantmentTargetKind.Relic) != 0; }
        internal static bool Household(GameObject obj) { return (Of(obj) & EnchantmentTargetKind.Household) != 0; }
        internal static bool Trinket(GameObject obj) { return (Of(obj) & EnchantmentTargetKind.Trinket) != 0; }
        internal static bool Repairable(GameObject obj)
        {
            EnchantmentTargetKind kind = Of(obj);
            return (kind & (EnchantmentTargetKind.Household | EnchantmentTargetKind.RepairOnly)) != 0
                && obj.IsRepairable && obj.Repairable != null && !string.IsNullOrEmpty(obj.CatalogName);
        }
        internal static bool Candidate(GameObject obj) { return Household(obj) || Trinket(obj) || Repairable(obj); }
    }
}
