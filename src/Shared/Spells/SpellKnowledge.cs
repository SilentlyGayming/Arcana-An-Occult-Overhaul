namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;

    internal enum SpellLearning { Study, Starting, NativeDisabled }

    internal enum SpellCategory { Spell, Charm, Curse, Ritual, Ability, Enchantment }

    internal sealed class SpellEntry
    {
        internal readonly string Id, NativeClass;
        internal readonly int Tier, MotiveIndex;
        internal readonly SpellCategory Category;
        internal readonly SpellLearning Learning;
        internal readonly float Cost;

        internal SpellEntry(string id, int tier, SpellCategory category, SpellLearning learning, string nativeClass, int motiveIndex, float cost)
        {
            Id = id; Tier = tier; Category = category; Learning = learning; NativeClass = nativeClass; MotiveIndex = motiveIndex; Cost = cost;
        }
    }

    internal static class SpellCatalog
    {
        internal const int LegendaryTier = 5;
        internal const float ConjureAppleCost = 6f;
        internal static readonly SpellEntry[] Entries = Create();
        private static readonly Dictionary<string, SpellEntry> ById = Index(Entries);

        private static SpellEntry[] Create()
        {
            List<SpellEntry> entries = new List<SpellEntry>();
            Add(entries, "good_luck", 0, SpellCategory.Charm, SpellLearning.Study, "CastGoodLuckCharm", 30f);
            Add(entries, "love", 2, SpellCategory.Charm, SpellLearning.Study, "CastLoveCharm", 48f);
            Add(entries, "sunlight", 3, SpellCategory.Charm, SpellLearning.Study, "CastSunlightCharm", 72f);
            Add(entries, "pestilence", 3, SpellCategory.Curse, SpellLearning.Study, "CastPestilenceCurse", 88f);
            Add(entries, "fire_blast", 0, SpellCategory.Spell, SpellLearning.Starting, "CastFireBlast", 12f);
            Add(entries, "ice_blast", 0, SpellCategory.Spell, SpellLearning.Starting, "CastIceBlast", 16f);
            Add(entries, "toadification", 2, SpellCategory.Curse, SpellLearning.Study, "CastToadify", 52f);
            Add(entries, "haunting", 2, SpellCategory.Curse, SpellLearning.Study, "CastHauntingCurse", 62f);
            Add(entries, "upgrade", 1, SpellCategory.Spell, SpellLearning.Study, "MagicallyUpgrade", 30f);
            Add(entries, "conversion", 1, SpellCategory.Ritual, SpellLearning.Study, "CastConvert", 45f);
            Add(entries, "restoration", 4, SpellCategory.Ritual, SpellLearning.Study, "CastRestoration", 100f);
            Add(entries, "reanimation", 4, SpellCategory.Ritual, SpellLearning.Study, "CastReanimate", 110f);
            string[] motives = { "bladder", "hunger", "energy", "hygiene", "fun", "social" };
            float[] charmCosts = { 30f, 34f, 0f, 30f, 0f, 0f };
            float[] curseCosts = { 36f, 40f, 0f, 36f, 0f, 0f };
            for (int i = 0; i < motives.Length; i++)
            {
                SpellLearning learning = i == 0 || i == 1 || i == 3 ? SpellLearning.Study : SpellLearning.NativeDisabled;
                string motive = motives[i];
                entries.Add(new SpellEntry("charm_" + motive, 2, SpellCategory.Charm, learning, "CastMotiveCharm", i, charmCosts[i]));
                entries.Add(new SpellEntry("curse_" + motive, 3, SpellCategory.Curse, learning, "CastMotiveCurse", i, curseCosts[i]));
            }
            return entries.ToArray();
        }

        private static void Add(List<SpellEntry> entries, string id, int tier, SpellCategory category, SpellLearning learning,
            string nativeClass, float cost)
        {
            entries.Add(new SpellEntry(id, tier, category, learning, nativeClass, -1, cost));
        }

        internal static SpellEntry Find(string id)
        {
            SpellEntry entry;
            return id != null && ById.TryGetValue(id, out entry) ? entry : null;
        }

        private static Dictionary<string, SpellEntry> Index(SpellEntry[] entries)
        {
            Dictionary<string, SpellEntry> result = new Dictionary<string, SpellEntry>(StringComparer.Ordinal);
            foreach (SpellEntry entry in entries) result.Add(entry.Id, entry);
            return result;
        }

        internal static bool CheatUnlockable(SpellEntry entry)
        {
            return entry != null && entry.Learning != SpellLearning.NativeDisabled && entry.Tier >= 0
                && entry.Tier < LegendaryTier;
        }

        internal static bool InnateDiscoverable(SpellEntry entry, int highestTier, bool known, bool castable)
        {
            return entry != null && castable && entry.Learning != SpellLearning.NativeDisabled && !known && entry.Tier >= 0
                && entry.Tier < LegendaryTier && entry.Tier <= highestTier;
        }

        internal static bool Discoverable(SpellEntry entry, int highestTier, bool known)
        {
            return entry != null && entry.Learning == SpellLearning.Study && !known && entry.Tier >= 0
                && entry.Tier < LegendaryTier && entry.Tier <= highestTier;
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Globalization;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;

    internal static class SpellKnowledge
    {
        internal static event Action<ulong> Changed;

        internal static SpellKnowledgeSkill Read(SimDescription sim, bool create)
        {
            if (sim == null || sim.SkillManager == null) return null;
            SpellKnowledgeSkill data = sim.SkillManager.GetElement(SpellKnowledgeSkill.KnowledgeGuid) as SpellKnowledgeSkill;
            if (data == null && create)
            {
                SpellKnowledgeRegistration.Register();
                sim.SkillManager.AddElement(SpellKnowledgeSkill.KnowledgeGuid);
                data = sim.SkillManager.GetElement(SpellKnowledgeSkill.KnowledgeGuid) as SpellKnowledgeSkill;
            }
            return data;
        }

        internal static void EnsureStarting(Sim actor)
        {
            if (!CastingContext.IsWitch(actor)) return;
            SpellKnowledgeSkill data = Read(actor.SimDescription, true);
            if (data == null) return;
            foreach (SpellEntry entry in SpellCatalog.Entries)
                if (entry.Learning == SpellLearning.Starting) data.Learn(entry.Id);
        }

        internal static bool Knows(Sim actor, SpellEntry entry)
        {
            if (actor == null || entry == null || entry.Learning == SpellLearning.NativeDisabled) return false;
            if (entry.Learning == SpellLearning.Starting) EnsureStarting(actor);
            SpellKnowledgeSkill data = Read(actor.SimDescription, false);
            return data != null && data.Knows(entry.Id);
        }

        internal static List<SpellEntry> Eligible(Sim actor)
        {
            List<SpellEntry> eligible = new List<SpellEntry>();
            if (MagicCasters.IsInnateCaster(actor))
            {
                int highest = MagicCasters.ReadRules(actor).HighestTier;
                SpellKnowledgeSkill known = Read(actor.SimDescription, false);
                foreach (SpellEntry entry in SpellCatalog.Entries)
                    if (SpellCatalog.InnateDiscoverable(entry, highest, known != null && known.Knows(entry.Id), SpellKnowledgeGates.InnateCastable(entry)))
                        eligible.Add(entry);
                return eligible;
            }
            if (!CastingContext.IsWitch(actor)) return eligible;
            EnsureStarting(actor);
            Rank rank;
            PerkProgressSource.Witch.ReadGameplay(actor.SimDescription, out rank);
            SpellKnowledgeSkill data = Read(actor.SimDescription, false);
            foreach (SpellEntry entry in SpellCatalog.Entries)
                if (SpellCatalog.Discoverable(entry, (int)rank, data != null && data.Knows(entry.Id))) eligible.Add(entry);
            return eligible;
        }

        internal static bool Learn(Sim actor, SpellEntry entry)
        {
            if (actor == null || entry == null) return false;
            SpellKnowledgeSkill data = Read(actor.SimDescription, true);
            if (data == null || !data.Learn(entry.Id)) return false;
            RaiseChanged(actor);
            return true;
        }

        internal static int UnlockAllOrdinary(Sim actor)
        {
            if (MagicCasters.IsInnateCaster(actor))
            {
                SpellKnowledgeSkill record = Read(actor.SimDescription, true);
                if (record == null) return -1;
                int count = 0;
                int highest = MagicCasters.ReadRules(actor).HighestLearnableTier;
                foreach (SpellEntry entry in SpellCatalog.Entries)
                    if (SpellCatalog.InnateDiscoverable(entry, highest, record.Knows(entry.Id),
                        SpellKnowledgeGates.InnateCastable(entry)) && record.Learn(entry.Id)) count++;
                RaiseChanged(actor);
                return count;
            }
            if (!CastingContext.IsWitch(actor)) return -1;
            EnsureStarting(actor);
            SpellKnowledgeSkill data = Read(actor.SimDescription, true);
            int learned = data == null ? -1 : data.LearnAllOrdinary();
            if (learned >= 0) RaiseChanged(actor);
            return learned;
        }

        internal static void RaiseChanged(Sim actor)
        {
            Action<ulong> handler = Changed;
            if (handler != null)
            {
                try { handler(actor.SimDescription.SimDescriptionId); }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Refreshing learned magic in the Journal", error); }
            }
        }

        internal static void Notify(Sim actor, string key, params object[] args)
        {
            actor.ShowTNSIfSelectable(JournalText.Format(key, args),
                StyledNotification.NotificationStyle.kGameMessagePositive, actor.ObjectId);
        }

        internal static string Name(SpellEntry entry) { return JournalText.Get("Arcana.Spell." + entry.Id + ".Name"); }
        internal static string Description(SpellEntry entry) { return JournalText.Get("Arcana.Spell." + entry.Id + ".Description"); }

        private static string Describe(SpellPowerQuote quote, SpellEntry entry, float cost)
        {
            string description = Description(entry);
            string key = entry.Id == "ice_blast" ? "Arcana.Spell.IceOtherTargets"
                : entry.Id == "sunlight" ? "Arcana.Spell.SunlightOtherTargets" : null;
            if (key == null) return description;
            float variant = quote.NativeVariant(entry);
            if (Math.Abs(variant - cost) < 0.005f) return description;
            return description + "\n\n" + JournalText.Format(key, variant.ToString("0.##", CultureInfo.CurrentCulture));
        }

        internal static void Populate(GrimoirePage page, SimIdentity identity)
        {
            Sim actor = identity == null || identity.Description == null ? null : identity.Description.CreatedSim;
            EnsureStarting(actor);
            SpellKnowledgeSkill data = Read(identity == null ? null : identity.Description, false);
            List<GrimoireEntry>[] categories = new List<GrimoireEntry>[GrimoirePage.CategoryCount];
            for (int i = 0; i < categories.Length; i++) categories[i] = new List<GrimoireEntry>();
            try
            {
                SpellPowerQuote quote = new SpellPowerQuote(actor);
                foreach (SpellEntry entry in SpellCatalog.Entries)
                {
                    if (data == null || !data.Knows(entry.Id) || entry.Learning == SpellLearning.NativeDisabled
                        || entry.Category == SpellCategory.Ability) continue;
                    float cost = quote.For(entry);
                    categories[(int)entry.Category].Add(new GrimoireEntry(entry.Id, Name(entry), OverviewProviders.GetRomanNumeral(entry.Tier + 1), entry.Tier,
                        cost, Describe(quote, entry, cost)));
                }
                categories[(int)SpellCategory.Ability] = InnateAbilities.Entries(identity, quote);
                categories[(int)SpellCategory.Enchantment] = EnchantmentCatalog.Entries(identity);
            }
            finally
            {
                page.SetAllEntries(categories);
            }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.SimIFace.CAS;
    using global::Sims3.SimIFace;

    [Persistable]
    public sealed class SpellKnowledgeSkill : Skill
    {
        internal const SkillNames KnowledgeGuid = (SkillNames)0xA9C4B6E1;
        private const uint VersionKey = 0xAC510001;
        private const uint SpellsKey = 0xAC510002;
        private const uint EnchantmentsKey = 0xAC510003;
        private const uint FairyPowerKey = 0xAC510010;
        private const uint FairyExhaustKey = 0xAC510011;
        private const uint FairyTimersKey = 0xAC510014;
        private const uint FairyBottlesKey = 0xAC510015;
        private const uint FairyBondsKey = 0xAC510016;
        private const uint FairyRefundStartKey = 0xAC510017;
        private const uint FairyRefundTotalKey = 0xAC510018;
        private const uint FairyValuesKey = 0xAC510019;
        private const uint EnchantSlotsKey = 0xAC51001A;
        private const uint EnchantCarriedKey = 0xAC51001B;
        private const uint EnchantReleasedKey = 0xAC51001C;
        private const int EnchantTextLimit = 400;
        private int version = 1;
        private List<string> known = new List<string>();
        private List<string> enchantments = new List<string>();
        private float fairyPower = float.NaN;
        private long fairyExhaustEnds;
        private List<string> fairyTimers = new List<string>();
        private List<string> fairyBottles = new List<string>();
        private List<string> fairyBonds = new List<string>();
        private long fairyRefundStart;
        private float fairyRefundTotal;
        private List<string> fairyValues = new List<string>();
        private List<string> enchantSlots = new List<string>();
        private List<string> enchantCarried = new List<string>();
        private List<string> enchantReleased = new List<string>();

        internal float FairyPower { get { return fairyPower; } set { fairyPower = float.IsInfinity(value) ? float.NaN : value; } }
        internal long FairyExhaustEnds { get { return fairyExhaustEnds; } set { fairyExhaustEnds = value; } }
        internal long FairyRefundStart { get { return fairyRefundStart; } set { fairyRefundStart = value; } }
        internal float FairyRefundTotal { get { return fairyRefundTotal; } set { fairyRefundTotal = value; } }
        internal List<string> FairyBottles { get { if (fairyBottles == null) fairyBottles = new List<string>(); return fairyBottles; } }
        internal List<string> FairyBonds { get { if (fairyBonds == null) fairyBonds = new List<string>(); return fairyBonds; } }
        internal List<string> EnchantmentSlots { get { if (enchantSlots == null) enchantSlots = new List<string>(); return enchantSlots; } }
        internal List<string> EnchantmentCarried { get { if (enchantCarried == null) enchantCarried = new List<string>(); return enchantCarried; } }
        internal List<string> EnchantmentReleased { get { if (enchantReleased == null) enchantReleased = new List<string>(); return enchantReleased; } }

        internal long Timer(string key) { return PairValues.ReadLong(fairyTimers, key); }
        internal void SetTimer(string key, long ticks) { fairyTimers = PairValues.Write(fairyTimers, key, ticks == 0 ? null : ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        internal void PruneTimers(long now) { fairyTimers = PairValues.PruneBefore(fairyTimers, now); }
        internal float Value(string key) { return PairValues.ReadFloat(fairyValues, key); }
        internal void SetValue(string key, float value) { fairyValues = PairValues.Write(fairyValues, key, value == 0f || float.IsNaN(value) ? null : value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)); }

        public SpellKnowledgeSkill() : this(KnowledgeGuid) { }
        public SpellKnowledgeSkill(SkillNames guid) : base(guid) { }

        internal static SpellKnowledgeSkill Prototype()
        {
            SpellKnowledgeSkill skill = new SpellKnowledgeSkill();
            skill.mNonPersistableData = new NonPersistableSkillData();
            skill.mNonPersistableData.Name = "Arcana.SpellKnowledge";
            skill.mNonPersistableData.Description = "Arcana.SpellKnowledge";
            skill.mNonPersistableData.MaxSkillLevel = 1;
            skill.mNonPersistableData.PointsForNextLevel = new int[] { int.MaxValue };
            skill.mNonPersistableData.SkillCategory = SkillCategory.Hidden;
            skill.mNonPersistableData.SkillProductVersion = ProductVersion.BaseGame;
            skill.mNonPersistableData.AvailableAgeSpecies = (CASAGSAvailabilityFlags)ulong.MaxValue;
            return skill;
        }

        public override Skill Clone(SimDescription owner)
        {
            SpellKnowledgeSkill copy = (SpellKnowledgeSkill)base.Clone(owner);
            copy.known = SpellKnowledgeRecord.Normalize(known);
            copy.enchantments = SpellKnowledgeRecord.Normalize(enchantments);
            copy.fairyTimers = new List<string>(fairyTimers ?? new List<string>());
            copy.fairyBottles = new List<string>(FairyBottles);
            copy.fairyBonds = new List<string>(FairyBonds);
            copy.fairyValues = new List<string>(fairyValues ?? new List<string>());
            copy.enchantSlots = new List<string>(EnchantmentSlots);
            copy.enchantCarried = new List<string>(EnchantmentCarried);
            copy.enchantReleased = new List<string>(EnchantmentReleased);
            return copy;
        }

        public override void OnSkillAddition(bool suppressTNS) { }

        public override bool OnLoadFixup()
        {
            known = SpellKnowledgeRecord.Normalize(known);
            enchantments = SpellKnowledgeRecord.Normalize(enchantments);
            if (fairyTimers == null) fairyTimers = new List<string>();
            if (fairyBottles == null) fairyBottles = new List<string>();
            if (fairyBonds == null) fairyBonds = new List<string>();
            if (fairyValues == null) fairyValues = new List<string>();
            if (enchantSlots == null) enchantSlots = new List<string>();
            if (enchantCarried == null) enchantCarried = new List<string>();
            if (enchantReleased == null) enchantReleased = new List<string>();
            if (version < 1) version = 1;
            SkillGainRate = 0f;
            return base.OnLoadFixup();
        }

        internal bool Knows(string id) { return known != null && known.Contains(id); }
        internal bool Learn(string id)
        {
            if (version > 1 || string.IsNullOrEmpty(id) || Knows(id)) return false;
            if (known == null) known = new List<string>();
            known.Add(id);
            return true;
        }

        internal bool KnowsEnchantment(string id) { return enchantments != null && enchantments.Contains(id); }

        internal bool LearnEnchantment(string id)
        {
            if (version > 1 || string.IsNullOrEmpty(id) || KnowsEnchantment(id)) return false;
            if (enchantments == null) enchantments = new List<string>();
            enchantments.Add(id);
            return true;
        }

        internal int LearnAllOrdinary()
        {
            if (version > 1) return -1;
            int learned = 0;
            foreach (SpellEntry entry in SpellCatalog.Entries)
                if (SpellCatalog.CheatUnlockable(entry) && Learn(entry.Id)) learned++;
            return learned;
        }

        public override bool ExportContent(IPropertyStreamWriter writer)
        {
            if (!base.ExportContent(writer)) return false;
            // Carried enchanted items are re-created by travel, so the records travel with whoever holds them.
            enchantCarried = EnchantmentRuntime.ExportCarried(SkillOwner, enchantCarried);
            return writer.WriteInt32(VersionKey, version)
                && writer.WriteString(SpellsKey, SpellKnowledgeRecord.Normalize(known).ToArray())
                && writer.WriteString(EnchantmentsKey, SpellKnowledgeRecord.Normalize(enchantments).ToArray())
                && writer.WriteFloat(FairyPowerKey, fairyPower)
                && writer.WriteInt64(FairyExhaustKey, fairyExhaustEnds)
                && writer.WriteString(FairyTimersKey, (fairyTimers ?? new List<string>()).ToArray())
                && writer.WriteString(FairyBottlesKey, FairyBottles.ToArray())
                && writer.WriteString(FairyBondsKey, FairyBonds.ToArray())
                && writer.WriteInt64(FairyRefundStartKey, fairyRefundStart)
                && writer.WriteFloat(FairyRefundTotalKey, fairyRefundTotal)
                && writer.WriteString(FairyValuesKey, (fairyValues ?? new List<string>()).ToArray())
                && writer.WriteString(EnchantSlotsKey, EnchantmentSlots.ToArray())
                && writer.WriteString(EnchantCarriedKey, EnchantmentCarried.ToArray())
                && writer.WriteString(EnchantReleasedKey, EnchantmentReleased.ToArray());
        }

        public override bool ImportContent(IPropertyStreamReader reader)
        {
            if (!base.ImportContent(reader)) return false;
            reader.ReadInt32(VersionKey, out version, 1);
            if (version < 1) version = 1;
            string[] ids;
            reader.ReadString(SpellsKey, out ids);
            known = SpellKnowledgeRecord.Normalize(ids);
            string[] recipes;
            reader.ReadString(EnchantmentsKey, out recipes);
            enchantments = SpellKnowledgeRecord.Normalize(recipes);
            reader.ReadFloat(FairyPowerKey, out fairyPower, float.NaN);
            if (float.IsInfinity(fairyPower)) fairyPower = float.NaN;
            reader.ReadInt64(FairyExhaustKey, out fairyExhaustEnds, 0);
            fairyTimers = ReadList(reader, FairyTimersKey);
            fairyBottles = ReadList(reader, FairyBottlesKey);
            fairyBonds = ReadList(reader, FairyBondsKey);
            reader.ReadInt64(FairyRefundStartKey, out fairyRefundStart, 0);
            reader.ReadFloat(FairyRefundTotalKey, out fairyRefundTotal, 0f);
            fairyValues = ReadList(reader, FairyValuesKey);
            enchantSlots = ReadList(reader, EnchantSlotsKey, EnchantTextLimit);
            enchantCarried = ReadList(reader, EnchantCarriedKey, EnchantTextLimit);
            enchantReleased = ReadList(reader, EnchantReleasedKey, EnchantTextLimit);
            SkillGainRate = 0f;
            return true;
        }

        private static List<string> ReadList(IPropertyStreamReader reader, uint key)
        {
            return ReadList(reader, key, 160);
        }

        private static List<string> ReadList(IPropertyStreamReader reader, uint key, int limit)
        {
            string[] values;
            reader.ReadString(key, out values);
            List<string> result = new List<string>();
            if (values != null) foreach (string value in values) if (!string.IsNullOrEmpty(value) && value.Length <= limit) result.Add(value);
            return result;
        }
    }

    internal sealed class SpellKnowledgeRegistration : SkillManager
    {
        private const string Message = "Arcana.Magic.ProficiencyIncreased";
        private static Skill.NonPersistableSkillData originalData;
        private static string description;
        private static string[] originalMessages, messages;

        internal static void Restore()
        {
            if (originalData == null) return;
            if (originalData.Description == Message) originalData.Description = description;
            if (originalData.LevelUpStrings == messages) originalData.LevelUpStrings = originalMessages;
            originalData = null;
            originalMessages = messages = null;
        }
        internal static void Register()
        {
            Skill casting = SkillManager.GetStaticSkill(SkillNames.Spellcasting);
            Skill.NonPersistableSkillData data = casting == null ? null : casting.NonPersistableData;
            if (data != null && originalData == null)
            {
                originalData = data;
                description = data.Description;
                originalMessages = data.LevelUpStrings;
                if (originalMessages != null)
                {
                    messages = (string[])originalMessages.Clone();
                    for (int i = 1; i < messages.Length; i++)
                        if (!string.IsNullOrEmpty(messages[i])) messages[i] = Message;
                    data.LevelUpStrings = messages;
                }
                data.Description = Message;
            }
            Skill existing;
            if (sDictionary.TryGetValue((ulong)SpellKnowledgeSkill.KnowledgeGuid, out existing))
            {
                if (!(existing is SpellKnowledgeSkill)) throw new InvalidOperationException("Arcana Spell Knowledge skill ID collision.");
                return;
            }
            sDictionary.Add((ulong)SpellKnowledgeSkill.KnowledgeGuid, SpellKnowledgeSkill.Prototype());
            sSkillEnumValues.AddNewEnumValue("ArcanaSpellKnowledge", SpellKnowledgeSkill.KnowledgeGuid);
        }
    }

    // Saved "key=value" pairs; keeping them as strings lets the same lists travel through ExportContent.
    internal static class PairValues
    {
        internal static string Read(List<string> pairs, string key)
        {
            if (pairs == null || string.IsNullOrEmpty(key)) return null;
            string prefix = key + "=";
            foreach (string pair in pairs) if (pair != null && pair.StartsWith(prefix, StringComparison.Ordinal)) return pair.Substring(prefix.Length);
            return null;
        }

        internal static long ReadLong(List<string> pairs, string key)
        {
            long value;
            string text = Read(pairs, key);
            return text != null && long.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out value) ? value : 0L;
        }

        internal static float ReadFloat(List<string> pairs, string key)
        {
            float value;
            string text = Read(pairs, key);
            return text != null && float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value) ? value : 0f;
        }

        internal static List<string> Write(List<string> pairs, string key, string value)
        {
            string prefix = key + "=";
            if (value == null && pairs != null)
            {
                bool changed = false;
                foreach (string pair in pairs)
                    if (pair == null || pair.StartsWith(prefix, StringComparison.Ordinal)) { changed = true; break; }
                if (!changed) return pairs;
            }
            List<string> result = new List<string>(pairs == null ? 1 : pairs.Count);
            if (pairs != null) foreach (string pair in pairs) if (pair != null && !pair.StartsWith(prefix, StringComparison.Ordinal)) result.Add(pair);
            if (value != null) result.Add(prefix + value);
            return result;
        }

        internal static List<string> PruneBefore(List<string> pairs, long now)
        {
            if (pairs == null) return new List<string>();
            List<string> result = null;
            for (int i = 0; i < pairs.Count; i++)
            {
                string pair = pairs[i];
                int split = pair == null ? -1 : pair.IndexOf('=');
                long value;
                bool expired = split > 0 && long.TryParse(pair.Substring(split + 1), System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out value) && value <= now;
                if (pair == null || expired)
                {
                    if (result == null)
                    {
                        result = new List<string>(pairs.Count);
                        for (int j = 0; j < i; j++) result.Add(pairs[j]);
                    }
                }
                else if (result != null) result.Add(pair);
            }
            return result ?? pairs;
        }
    }

    internal static class SpellKnowledgeRecord
    {
        internal static List<string> Normalize(IEnumerable<string> incoming)
        {
            List<string> result = new List<string>();
            if (incoming != null)
            {
                foreach (string id in incoming)
                {
                    if (string.IsNullOrEmpty(id) || id.Length > 128 || result.Contains(id)) continue;
                    result.Add(id);
                }
            }
            return result;
        }
    }
}
