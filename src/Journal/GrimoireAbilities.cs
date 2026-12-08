namespace SupernaturalExpanded.Journal
{
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;

    internal static class InnateAbilities
    {
        private const int WishTier = 4;
        private static readonly string[] GenieLampRow = { "genie_lamp", "Arcana.Ability.genie_lamp.Name", "Arcana.Ability.genie_lamp.Description" };

        internal static List<GrimoireEntry> Entries(SimIdentity identity, SpellPowerQuote quote)
        {
            Sim actor = identity == null || identity.Description == null ? null : identity.Description.CreatedSim;
            CasterKind kind;
            if (!MagicCasters.TryKind(actor, out kind)) return new List<GrimoireEntry>();
            if (kind == CasterKind.Witch) return WitchAbilities.Entries(identity);
            List<GrimoireEntry> entries = new List<GrimoireEntry>();
            if (kind == CasterKind.Genie)
            {
                CastingRules rules = MagicCasters.ReadRules(actor);
                foreach (GenieAbility ability in GenieAbilities.All)
                {
                    if ((rules.Rank < ability.Rank && !rules.AllPerks) || ability.Id == "genie_release") continue;
                    string tier = ability.CanFail ? OverviewProviders.GetRomanNumeral(ability.Tier + 1) : "";
                    GrimoireEntry entry = new GrimoireEntry(ability.Id, JournalText.Get(ability.NameKey), tier, ability.Tier,
                        ability.CostFor(rules), AbilityDetails.Description(ability.DescriptionKey.Substring(0, ability.DescriptionKey.Length - 12)));
                    AbilityDetails.Finish(entry, AbilityDetails.GenieDuration(ability.Id, rules.SilkenCommand ? 1f + CastingRules.SilkenEnsorcelLonger : 1f));
                    entries.Add(entry);
                }
                AddPerkAbilities(entries, actor, rules);
                return entries;
            }
            return FairyAbilityCatalog.Entries(identity);
        }

        private static void AddPerkAbilities(List<GrimoireEntry> entries, Sim actor, CastingRules rules)
        {
            if (LampRetreat.Unlocked(actor, rules))
            {
                GrimoireEntry lamp = new GrimoireEntry("genie_lamp", JournalText.Get(GenieLampRow[1]), "III", 2, 0f,
                    AbilityDetails.Description(GenieLampRow[2].Substring(0, GenieLampRow[2].Length - 12)));
                AbilityDetails.Finish(lamp, AbilityDetails.Duration("Resting")); entries.Add(lamp);
            }
            if (GeniePerks.Owns(actor.SimDescription, "HeartsDesire") && rules.Lampbound)
            {
                for (int index = 0; index < BlessingRules.Count; index++)
                {
                    string name = BlessingRules.Names[index];
                    GrimoireEntry blessing = new GrimoireEntry("genie_blessing_" + name.ToLowerInvariant(), GenieBlessings.Name((Blessing)index),
                        OverviewProviders.GetRomanNumeral(4), 3, BlessingRules.CostFor(rules),
                        AbilityDetails.Description("Arcana.Genie.Blessing." + name));
                    AbilityDetails.Finish(blessing, JournalText.Format("Arcana.Ability.Duration.Blessing", MagicCostRules.Number(BlessingRules.Hours), MagicCostRules.Number(BlessingRules.DesiredHours))); entries.Add(blessing);
                }
            }
            if (rules.Rank < Rank.HighWitch && !rules.AllPerks) return;
            // Counterattack (Unbound) and Genie Law (Lampbound) are exclusive in ordinary play; an UnlockAllPerks
            // Sim holds both and gets both wishes.
            if (rules.Counterattack) AddWish(entries, actor, rules, WishMode.Own);
            if (rules.GenieLaw) AddWish(entries, actor, rules, WishMode.Other);
        }

        private static void AddWish(List<GrimoireEntry> entries, Sim actor, CastingRules rules, WishMode mode)
        {
            bool own = mode == WishMode.Own;
            GenieMagicSkill skill = GeniePower.Read(actor.SimDescription, false);
            GrimoireEntry wish = new GrimoireEntry(own ? "genie_own_wish" : "genie_wish",
                JournalText.Get(own ? "Arcana.Genie.Wish.Menu.Own" : "Arcana.Genie.Wish.Menu.Other"),
                "V", WishTier, GenieWishes.Cost(actor, mode),
                JournalText.Get(own ? "Arcana.Genie.Wish.OwnDescription" : "Arcana.Genie.Wish.OtherDescription") + "\n\n" + JournalText.Format("Arcana.Journal.Grimoire.Enchantment.Effect", JournalText.Get(own ? "Arcana.Genie.Wish.OwnEffect" : "Arcana.Genie.Wish.OtherEffect")),
                GenieWishes.CanPay(mode, rules, skill));
            AbilityDetails.Finish(wish, AbilityDetails.Duration("Instant")); entries.Add(wish);
        }

        private static GrimoireEntry Entry(string[] row, float cost)
        {
            return new GrimoireEntry(row[0], JournalText.Get(row[1]), "", 0, cost, JournalText.Get(row[2]));
        }

        private static GrimoireEntry Entry(string[] row, float cost, int tier)
        {
            return new GrimoireEntry(row[0], JournalText.Get(row[1]), OverviewProviders.GetRomanNumeral(tier + 1), tier, cost, JournalText.Get(row[2]));
        }
    }

    internal static class WitchAbilities
    {
        internal const string AppleId = "conjure_apple";

        internal static List<GrimoireEntry> Entries(SimIdentity identity)
        {
            List<GrimoireEntry> entries = new List<GrimoireEntry>();
            Sim actor = identity == null || identity.Description == null ? null : identity.Description.CreatedSim;
            if (CastingContext.IsWitch(actor))
            {
                bool evil = actor.TraitManager != null && actor.TraitManager.HasElement(TraitNames.Evil);
                entries.Add(new GrimoireEntry(AppleId,
                    JournalText.Get(evil ? "Arcana.Ability.ConjurePoisonedApple.Name" : "Arcana.Ability.ConjureApple.Name"),
                    "I", 0, SpellCatalog.ConjureAppleCost, JournalText.Get(evil
                        ? "Arcana.Ability.ConjurePoisonedApple.Description" : "Arcana.Ability.ConjureApple.Description")));
            }
            return entries;
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Reflection;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Core;

    internal static class AbilityDetails
    {
        internal static string Description(string prefix)
        { return JournalText.Get(prefix + ".Description") + "\n\n" + JournalText.Format("Arcana.Journal.Grimoire.Enchantment.Effect", JournalText.Get(prefix + ".Effect")); }
        internal static string Duration(string name) { return JournalText.Get("Arcana.Ability.Duration." + name); }
        internal static string Hours(float hours) { return JournalText.Format("Arcana.Ability.Duration.Hours", MagicCostRules.Number(hours)); }
        internal static string Minutes(float minutes)
        { return minutes >= 60f ? Hours(minutes / 60f) : JournalText.Format("Arcana.Ability.Duration.Minutes", MagicCostRules.Number(minutes)); }
        internal static void Finish(GrimoireEntry entry, string duration)
        {
            entry.Duration = duration;
            entry.Requirement = entry.Description + (String.IsNullOrEmpty(duration) ? String.Empty : "\n\n" + JournalText.Format("Arcana.Journal.Grimoire.Enchantment.Duration", duration));
        }
        internal static string BuffDuration(BuffNames name) { return BuffDuration(name, 1f); }
        internal static string BuffDuration(BuffNames name, float multiplier)
        {
            BuffInstance buff;
            if (BuffManager.BuffDictionary.TryGetValue((ulong)name, out buff) && buff.TimeoutCount > 0f)
                return Minutes(buff.TimeoutCount * multiplier);
            return Duration("Released");
        }
        internal static string GenieDuration(string id) { return GenieDuration(id, 1f); }
        internal static string GenieDuration(string id, float ensorcelMultiplier)
        {
            if (id == "genie_ensorcel") return BuffDuration(BuffNames.Ensorcelled, ensorcelMultiplier);
            if (id == "genie_meal") return Duration("Meal");
            if (id == "genie_enchant_home")
            {
                FieldInfo field = typeof(Lot).GetField("kEnchantmentDuration", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (field != null) return Minutes(Convert.ToSingle(field.GetValue(null)));
                return Duration("Active");
            }
            return Duration("Instant");
        }
        internal static string FairyDuration(string id)
        {
            if (id.StartsWith("aura_", StringComparison.Ordinal)) return Duration("Active");
            if (id.EndsWith("_trap", StringComparison.Ordinal)) return Duration("Triggered");
            switch (id)
            {
                case "absorb_emotion": case "bottle_emotion": case "false_face": return Hours(12f);
                case "project_emotion": case "elfshot": return Hours(6f);
                case "disappearing_act": return Hours(1f);
                case "twist_fortune": case "mixed_blessings": return Hours(24f);
                case "lasting_feelings": return Duration("Released");
                case "enchanted_grove": return Duration("Resting");
                case "bestow_fairy_essence": return Duration("Permanent");
                case "shattering_veil": return Hours(72f);
                default: return String.Empty;
            }
        }
    }
}
