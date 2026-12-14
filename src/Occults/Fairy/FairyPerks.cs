namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Skills;

    internal static class FairyPerkLayer
    {
        internal static FairyRules Read(PerkRecord record)
        {
            FairyRules rules = new FairyRules();
            rules.Active = true;
            if (record == null) return rules;
            rules.Essence = Math.Min(3, record.TierOf("FaerieEssence"));
            rules.SweetDreams = Math.Min(3, record.TierOf("SweetDreams"));
            rules.FairTrade = Math.Min(3, record.TierOf("GiftOfTheFae"));
            rules.SweetTooth = Owns(record, "EmotionalAppetite");
            rules.Resonance = Owns(record, "Resonance");
            rules.Feeling = Owns(record, "FairyGraces");
            rules.Catching = Owns(record, "KindredSpirits");
            rules.Court = Owns(record, "HeartOfTheCourt");
            rules.OddJobs = Owns(record, "Spellbinding");
            rules.DustBunnies = Owns(record, "FairyDust");
            rules.TwiceCharmed = Owns(record, "MasterCraftsman");
            rules.Relics = Owns(record, "GreaterEnchantment");
            rules.MadeToLast = Owns(record, "LivingMagic");
            rules.Heirlooms = Owns(record, "Masterwork");
            rules.FairyRing = Owns(record, "NurtureNature");
            rules.MagicBeans = Owns(record, "ForagerFae");
            rules.DewDrop = Owns(record, "ChildOfTheEarth");
            rules.GoodFolk = Owns(record, "WildGrowth");
            rules.Birds = Owns(record, "AncientGrove");
            rules.Changeling = Owns(record, "MotherNaturesGift");
            rules.Trickster = Owns(record, "TheTrickster");
            rules.Mistaken = Owns(record, "SilverTongue");
            rules.FortunesFool = Owns(record, "FortunesFool");
            rules.LastLaugh = Owns(record, "TheLastLaugh");
            rules.Deceiver = Owns(record, "TheGreatDeceiver");
            rules.DreadWolf = Owns(record, "TheDreadWolf");
            return rules;
        }

        private static bool Owns(PerkRecord record, string key)
        {
            return record.TierOf(key) > 0;
        }
    }

    internal static class FairyTree
    {
        internal const uint Reverie = 0xFFD64F9C;
        internal const uint Tinker = 0xFF7B3FC4;
        internal const uint FirstBorn = 0xFF2E8B57;
        internal const uint Fool = 0xFFC49400;
        internal const int SlotCount = 27;

        private static readonly uint[] BranchColors = { Reverie, Tinker, FirstBorn, Fool };
        private static readonly uint[] EntryColors = { 0xFFFF99DF, 0xFFC192FE, 0xFF6CD296, 0xFFFAE075 };

        private static readonly string[][] PathPerks =
        {
            new[] { "Heartstrings", "EmotionalAppetite", "Resonance", "FairyGraces", "KindredSpirits", "HeartOfTheCourt" },
            new[] { "Spellbinding", "FairyDust", "MasterCraftsman", "GreaterEnchantment", "LivingMagic", "Masterwork" },
            new[] { "NurtureNature", "ForagerFae", "ChildOfTheEarth", "WildGrowth", "AncientGrove", "MotherNaturesGift" },
            new[] { "TheTrickster", "SilverTongue", "FortunesFool", "TheLastLaugh", "TheGreatDeceiver", "TheDreadWolf" }
        };

        internal static readonly OccultTree Tree = Create();

        private static OccultTree Create()
        {
            OccultTree tree = new OccultTree(0x53E16000, "Arcana.Fairy.Perk.", FairyProgressStore.Ledger,
                JournalText.Get("Arcana.LifeState.Name.Fairy"), JournalText.Get("Arcana.Journal.Perks.Points"),
                JournalText.Get("Arcana.Fairy.Perks.PointsHelp"),
                FairyRanks.Texts(FairyRanks.ShortKeys), FairyRanks.Texts(FairyRanks.FullKeys), CreatePerks());
            tree.RankUnlocks = FairyRanks.UnlockKeys;
            tree.Benefits = FairyPerkBenefits.For;
            tree.HasUltimateRow = true;
            tree.FoundationColor = OccultAssetData.Accent(Sims3.UI.Hud.OccultTypes.Fairy);

            string[] names =
            {
                JournalText.Get("Arcana.Fairy.Path.Reverie"), JournalText.Get("Arcana.Fairy.Path.Tinker"),
                JournalText.Get("Arcana.Fairy.Path.FirstBorn"), JournalText.Get("Arcana.Fairy.Path.Fool")
            };
            List<PerkConnection> connections = new List<PerkConnection>();
            PerkPath[] paths = new PerkPath[PathPerks.Length];
            PerkSlot[] entries = new PerkSlot[PathPerks.Length];
            for (int i = 0; i < PathPerks.Length; i++)
            {
                Perk[] line = Group(tree.Perks, PathPerks[i]);
                PerkSlot[] third = { line[1], line[2] };
                connections.Add(new PerkConnection(new PerkSlot[] { line[0] }, third, EntryColors[i]));
                connections.Add(new PerkConnection(third, new PerkSlot[] { line[3] }, BranchColors[i]));
                connections.Add(new PerkConnection(new PerkSlot[] { line[3] }, new PerkSlot[] { line[4] }, BranchColors[i]));
                connections.Add(new PerkConnection(new PerkSlot[] { line[4] }, new PerkSlot[] { line[5] }, BranchColors[i]));
                entries[i] = line[0];
                paths[i] = new PerkPath(names[i], line[0]);
            }
            tree.Paths = paths;
            tree.Connections = connections.ToArray();
            tree.Foundation = new PerkFoundation(Group(tree.Perks, new[] { "FaerieEssence", "SweetDreams", "GiftOfTheFae" }), entries);
            return tree;
        }

        private static float Axis(int path)
        {
            return 1.5f + (path - (BranchColors.Length - 1) / 2f) * PowerLayout.BranchPitch / PowerLayout.PitchX;
        }

        private static Perk[] CreatePerks()
        {
            Perk[] perks = new Perk[]
            {
                Power("FaerieEssence", Rank.Novice, 0.5f, JournalText.Get("Arcana.Fairy.Perk.FaerieEssence.Name"), 1, 1, 1),
                Power("SweetDreams", Rank.Novice, 1.5f, JournalText.Get("Arcana.Fairy.Perk.SweetDreams.Name"), 1, 1, 1),
                Power("GiftOfTheFae", Rank.Novice, 2.5f, JournalText.Get("Arcana.Fairy.Perk.GiftOfTheFae.Name"), 1, 1, 1),
                Power("Heartstrings", Rank.Apprentice, Axis(0), JournalText.Get("Arcana.Fairy.Perk.Heartstrings.Name"), 2),
                Power("EmotionalAppetite", Rank.Adept, Axis(0) - 0.5f, JournalText.Get("Arcana.Fairy.Perk.EmotionalAppetite.Name"), 3),
                Power("Resonance", Rank.Adept, Axis(0) + 0.5f, JournalText.Get("Arcana.Fairy.Perk.Resonance.Name"), 3),
                Power("FairyGraces", Rank.Master, Axis(0), JournalText.Get("Arcana.Fairy.Perk.FairyGraces.Name"), 4),
                Power("KindredSpirits", Rank.HighWitch, Axis(0), JournalText.Get("Arcana.Fairy.Perk.KindredSpirits.Name"), 5),
                Power("HeartOfTheCourt", Rank.HighWitch, Axis(0), JournalText.Get("Arcana.Fairy.Perk.HeartOfTheCourt.Name"), 6),
                Power("Spellbinding", Rank.Apprentice, Axis(1), JournalText.Get("Arcana.Fairy.Perk.Spellbinding.Name"), 2),
                Power("FairyDust", Rank.Adept, Axis(1) - 0.5f, JournalText.Get("Arcana.Fairy.Perk.FairyDust.Name"), 3),
                Power("MasterCraftsman", Rank.Adept, Axis(1) + 0.5f, JournalText.Get("Arcana.Fairy.Perk.MasterCraftsman.Name"), 3),
                Power("GreaterEnchantment", Rank.Master, Axis(1), JournalText.Get("Arcana.Fairy.Perk.GreaterEnchantment.Name"), 4),
                Power("LivingMagic", Rank.HighWitch, Axis(1), JournalText.Get("Arcana.Fairy.Perk.LivingMagic.Name"), 5),
                Power("Masterwork", Rank.HighWitch, Axis(1), JournalText.Get("Arcana.Fairy.Perk.Masterwork.Name"), 6),
                Power("NurtureNature", Rank.Apprentice, Axis(2), JournalText.Get("Arcana.Fairy.Perk.NurtureNature.Name"), 2),
                Power("ForagerFae", Rank.Adept, Axis(2) - 0.5f, JournalText.Get("Arcana.Fairy.Perk.ForagerFae.Name"), 3),
                Power("ChildOfTheEarth", Rank.Adept, Axis(2) + 0.5f, JournalText.Get("Arcana.Fairy.Perk.ChildOfTheEarth.Name"), 3),
                Power("WildGrowth", Rank.Master, Axis(2), JournalText.Get("Arcana.Fairy.Perk.WildGrowth.Name"), 4),
                Power("AncientGrove", Rank.HighWitch, Axis(2), JournalText.Get("Arcana.Fairy.Perk.AncientGrove.Name"), 5),
                Power("MotherNaturesGift", Rank.HighWitch, Axis(2), JournalText.Get("Arcana.Fairy.Perk.MotherNaturesGift.Name"), 6),
                Power("TheTrickster", Rank.Apprentice, Axis(3), JournalText.Get("Arcana.Fairy.Perk.TheTrickster.Name"), 2),
                Power("SilverTongue", Rank.Adept, Axis(3) - 0.5f, JournalText.Get("Arcana.Fairy.Perk.SilverTongue.Name"), 3),
                Power("FortunesFool", Rank.Adept, Axis(3) + 0.5f, JournalText.Get("Arcana.Fairy.Perk.FortunesFool.Name"), 3),
                Power("TheLastLaugh", Rank.Master, Axis(3), JournalText.Get("Arcana.Fairy.Perk.TheLastLaugh.Name"), 4),
                Power("TheGreatDeceiver", Rank.HighWitch, Axis(3), JournalText.Get("Arcana.Fairy.Perk.TheGreatDeceiver.Name"), 5),
                Power("TheDreadWolf", Rank.HighWitch, Axis(3), JournalText.Get("Arcana.Fairy.Perk.TheDreadWolf.Name"), 6)
            };
            if (perks.Length != SlotCount)
            {
                throw new InvalidOperationException("The Fairy perk tree must hold exactly " + SlotCount + " perks.");
            }

            Perk[] foundation = Group(perks, new[] { "FaerieEssence", "SweetDreams", "GiftOfTheFae" });
            Perk[] fourth = new Perk[PathPerks.Length];
            for (int i = 0; i < PathPerks.Length; i++)
            {
                Perk[] line = Group(perks, PathPerks[i]);
                line[0].RequiresAny = foundation;
                line[1].Requires = line[0];
                line[2].Requires = line[0];
                line[3].RequiresAny = new[] { line[1], line[2] };
                line[4].Requires = line[3];
                line[5].Requires = line[4];
                line[5].Ultimate = true;
                line[0].Face = EntryColors[i];
                for (int j = 1; j < line.Length; j++)
                {
                    line[j].Face = BranchColors[i];
                }
                fourth[i] = line[3];
            }

            for (int i = 0; i < fourth.Length; i++)
            {
                List<Perk> rivals = new List<Perk>(fourth);
                rivals.RemoveAt(i);
                fourth[i].Excludes = rivals.ToArray();
            }
            return perks;
        }

        private static Perk[] Group(Perk[] perks, string[] keys)
        {
            Perk[] group = new Perk[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                group[i] = Find(perks, keys[i]);
            }
            return group;
        }

        private static Perk Find(Perk[] perks, string key)
        {
            foreach (Perk perk in perks)
            {
                if (perk.Key == key) return perk;
            }
            throw new ArgumentException("Unknown Fairy perk " + key);
        }

        private static Perk Power(string key, Rank rank, float lane, string name, params int[] costs)
        { return Perk.AtLane(key, rank, lane, name, costs); }
    }

    internal static class FairyPerkBenefits
    {
        internal static TooltipModifier[] For(Perk perk, int descriptionIndex)
        {
            int level = perk.PreviewIndex(descriptionIndex) + 1;
            List<TooltipModifier> lines = new List<TooltipModifier>();
            switch (perk.Key)
            {
                case "FaerieEssence":
                    Add(lines, JournalText.Format("Arcana.Fairy.Benefit.MaxPower", Signed(10f * level)));
                    if (level == 3)
                    {
                        Add(lines, JournalText.Format("Arcana.Fairy.Benefit.DepletedDuration", Signed(-50f)));
                    }
                    break;
                case "SweetDreams":
                    Add(lines, JournalText.Format("Arcana.Fairy.Benefit.RestRegen", Signed(10f * level)));
                    if (level == 3)
                    {
                        Add(lines, JournalText.Get("Arcana.Fairy.Benefit.HouseNeeds"));
                    }
                    break;
                case "GiftOfTheFae":
                    Add(lines, JournalText.Format("Arcana.Fairy.Benefit.AbilityCost", Signed(level == 1 ? -10f : (level == 2 ? -15f : -20f))));
                    break;
                case "Heartstrings":
                    Benefits(lines, "Heartstrings", 4);
                    break;
                case "EmotionalAppetite":
                    Benefits(lines, "EmotionalAppetite", 3);
                    break;
                case "Resonance":
                    Benefits(lines, "Resonance", 2);
                    break;
                case "FairyGraces":
                    Benefits(lines, "FairyGraces", 3);
                    break;
                case "KindredSpirits":
                    Benefits(lines, "KindredSpirits", 3);
                    break;
                case "HeartOfTheCourt":
                    Benefits(lines, "HeartOfTheCourt", 3);
                    break;
                case "Spellbinding":
                    Benefits(lines, "Spellbinding", 3);
                    break;
                case "FairyDust":
                    Benefits(lines, "FairyDust", 2);
                    break;
                case "MasterCraftsman":
                    Benefits(lines, "MasterCraftsman", 2);
                    break;
                case "GreaterEnchantment":
                    Benefits(lines, "GreaterEnchantment", 4);
                    break;
                case "LivingMagic":
                    Benefits(lines, "LivingMagic", 3);
                    break;
                case "Masterwork":
                    Benefits(lines, "Masterwork", 3);
                    break;
                case "NurtureNature":
                    Benefits(lines, "NurtureNature", 2);
                    break;
                case "ForagerFae":
                    Benefits(lines, "ForagerFae", 2);
                    break;
                case "ChildOfTheEarth":
                    Benefits(lines, "ChildOfTheEarth", 2);
                    break;
                case "WildGrowth":
                    Benefits(lines, "WildGrowth", 3);
                    break;
                case "AncientGrove":
                    Benefits(lines, "AncientGrove", 3);
                    break;
                case "MotherNaturesGift":
                    Benefits(lines, "MotherNaturesGift", 2);
                    break;
                case "TheTrickster":
                    Benefits(lines, "TheTrickster", 5);
                    break;
                case "SilverTongue":
                    Benefits(lines, "SilverTongue", 2);
                    break;
                case "FortunesFool":
                    Benefits(lines, "FortunesFool", 2);
                    break;
                case "TheLastLaugh":
                    Benefits(lines, "TheLastLaugh", 6);
                    break;
                case "TheGreatDeceiver":
                    Benefits(lines, "TheGreatDeceiver", 4);
                    break;
                case "TheDreadWolf":
                    Benefits(lines, "TheDreadWolf", 4);
                    break;
            }
            return lines.ToArray();
        }

        private static void Benefits(List<TooltipModifier> lines, string key, int count)
        {
            for (int i = 1; i <= count; i++)
                lines.Add(new TooltipModifier(JournalText.Get("Arcana.Fairy.Benefit." + key + "." + i.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    true, false));
        }

        private static void Add(List<TooltipModifier> lines, string text)
        {
            lines.Add(new TooltipModifier(text, true, false));
        }

        private static string Signed(float amount)
        {
            return PercentText.Format(amount, true);
        }
    }

    internal static class FairyRanks
    {
        private const string Placeholder = "{Name}";

        internal static readonly string[] ShortKeys =
        {
            "Arcana.Fairy.Rank.Short.Faint", "Arcana.Fairy.Rank.Short.Glowing", "Arcana.Fairy.Rank.Short.Glimmering",
            "Arcana.Fairy.Rank.Short.Brilliant", "Arcana.Fairy.Rank.Short.Radiant"
        };

        internal static readonly string[] FullKeys =
        {
            "Arcana.Fairy.Rank.Full.Faint", "Arcana.Fairy.Rank.Full.Glowing", "Arcana.Fairy.Rank.Full.Glimmering",
            "Arcana.Fairy.Rank.Full.Brilliant", "Arcana.Fairy.Rank.Full.Radiant"
        };

        internal static readonly string[] DescriptionKeys =
        {
            "Arcana.Fairy.Rank.Description.Faint", "Arcana.Fairy.Rank.Description.Glowing", "Arcana.Fairy.Rank.Description.Glimmering",
            "Arcana.Fairy.Rank.Description.Brilliant", "Arcana.Fairy.Rank.Description.Radiant"
        };

        internal static readonly string[] UnlockKeys =
        {
            "Arcana.Fairy.Rank.Unlock.1", "Arcana.Fairy.Rank.Unlock.2", "Arcana.Fairy.Rank.Unlock.3",
            "Arcana.Fairy.Rank.Unlock.4", "Arcana.Fairy.Rank.Unlock.5"
        };

        internal static string[] Texts(string[] keys)
        {
            string[] texts = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                texts[i] = JournalText.Get(keys[i]);
            }
            return texts;
        }

        internal static string FullName(Rank rank)
        {
            return JournalText.Get(FullKeys[Index(rank)]);
        }

        internal static string Description(Rank rank, string firstName)
        {
            string name = string.IsNullOrEmpty(firstName) ? JournalText.Get("Arcana.Common.ThisSim") : firstName;
            return JournalText.Get(DescriptionKeys[Index(rank)]).Replace(Placeholder, name);
        }

        private static int Index(Rank rank)
        {
            return Math.Max(0, Math.Min(FullKeys.Length - 1, (int)rank));
        }
    }

    internal static class FairyRankReader
    {
        internal static bool TryRead(SimDescription sim, out Rank rank)
        {
            rank = Rank.Novice;
            if (sim == null || sim.SkillManager == null) return false;
            Skill skill = sim.SkillManager.GetElement(SkillNames.FairyMagic);
            if (skill == null) return false;
            rank = CastingRules.RankForSkill(skill.SkillLevel);
            return true;
        }
    }
}
