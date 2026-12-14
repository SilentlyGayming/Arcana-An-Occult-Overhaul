namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;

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
    }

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
        internal static string BuffDuration(BuffNames name, float multiplier)
        {
            BuffInstance buff;
            if (BuffManager.BuffDictionary.TryGetValue((ulong)name, out buff) && buff.TimeoutCount > 0f)
                return Minutes(buff.TimeoutCount * multiplier);
            return Duration("Released");
        }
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

    internal sealed class GrimoireEntry
    {
        internal readonly string Id;
        internal readonly string Name;
        internal readonly string TierName;
        internal readonly int TierOrder;
        internal readonly float EnergyCost;
        internal readonly string Description;
        internal readonly bool? Available;
        internal string ObjectType = String.Empty;
        internal string Requirement = String.Empty;
        internal GrimoireIngredient[] Ingredients = new GrimoireIngredient[0];
        internal string Duration = String.Empty;
        internal bool Permanent;
        internal bool TierAvailable = true;
        internal string CostCaption;

        internal GrimoireEntry(string id, string name, string tierName, int tierOrder, float energyCost)
            : this(id, name, tierName, tierOrder, energyCost, null)
        {
        }

        internal GrimoireEntry(string id, string name, string tierName, int tierOrder, float energyCost, string description)
            : this(id, name, tierName, tierOrder, energyCost, description, null)
        {
        }

        internal GrimoireEntry(string id, string name, string tierName, int tierOrder, float energyCost, string description, bool? available)
        {
            if (String.IsNullOrEmpty(id)) throw new ArgumentException("An entry needs a stable ID", "id");
            Id = id;
            Name = name ?? String.Empty;
            TierName = tierName ?? String.Empty;
            TierOrder = tierOrder;
            EnergyCost = energyCost;
            Description = description ?? String.Empty;
            Available = available;
        }
    }

    internal sealed class GrimoirePage
    {
        internal const int CategoryCount = (int)SpellCategory.Enchantment + 1;
        internal const int VisibleRows = 15;
        private const int EnchantmentRows = 13;
        private const float IconSize = 26f;
        private const float IconGap = 8f;
        private const float HeaderHeight = 29f;
        private const float RowHeight = 30f;
        private const float ScrollWidth = 15f;
        private const float ScrollArrowHeight = 15f;
        private const float ScrollGap = 6f;
        private const float OutlineInset = 3f;
        private const float OutlineBottomExtra = 2f;
        private const float TabTop = WindowGeometry.ContentTop + 14f;
        private const float PaneTop = TabTop + 54f;
        private const float PaneHeight = HeaderHeight + VisibleRows * RowHeight + 3f;
        private const float DescriptionGap = 8f;
        private const float BottomPad = 12f;
        private const float DescriptionHeight = WindowGeometry.ContentBottom - BottomPad - (PaneTop + PaneHeight + DescriptionGap);
        private const int MaxDescriptionLength = 240;
        private const float DetailMetaGap = 16f;
        private const int WheelRows = 1;
        // Display order is independent of the stable category IDs used by the data providers.
        internal static readonly int[] CategoryOrder = {
            (int)SpellCategory.Spell, (int)SpellCategory.Charm, (int)SpellCategory.Curse,
            (int)SpellCategory.Ritual, (int)SpellCategory.Enchantment, (int)SpellCategory.Ability
        };
        private static readonly string[] Categories = {
            JournalText.Get("Arcana.Journal.Grimoire.Category.Spells"), JournalText.Get("Arcana.Journal.Grimoire.Category.Charms"),
            JournalText.Get("Arcana.Journal.Grimoire.Category.Curses"), JournalText.Get("Arcana.Journal.Grimoire.Category.Rituals"),
            JournalText.Get("Arcana.Journal.Grimoire.Category.Abilities"), JournalText.Get("Arcana.Journal.Grimoire.Category.Enchantments")
        };
        private static readonly string[] EmptyMessages = {
            JournalText.Get("Arcana.Journal.Grimoire.EmptyList.Spells"), JournalText.Get("Arcana.Journal.Grimoire.EmptyList.Charms"),
            JournalText.Get("Arcana.Journal.Grimoire.EmptyList.Curses"), JournalText.Get("Arcana.Journal.Grimoire.EmptyList.Rituals"),
            JournalText.Get("Arcana.Journal.Grimoire.EmptyList.Abilities"), JournalText.Get("Arcana.Journal.Grimoire.EmptyList.Enchantments")
        };
        private static readonly string[] SelectPrompts = {
            JournalText.Get("Arcana.Journal.Grimoire.Select.Spells"), JournalText.Get("Arcana.Journal.Grimoire.Select.Charms"),
            JournalText.Get("Arcana.Journal.Grimoire.Select.Curses"), JournalText.Get("Arcana.Journal.Grimoire.Select.Rituals"),
            JournalText.Get("Arcana.Journal.Grimoire.Select.Abilities"), JournalText.Get("Arcana.Journal.Grimoire.Select.Enchantments")
        };
        private static readonly string[] EmptyPrompts = {
            JournalText.Get("Arcana.Journal.Grimoire.EmptyDetails.Spells"), JournalText.Get("Arcana.Journal.Grimoire.EmptyDetails.Charms"),
            JournalText.Get("Arcana.Journal.Grimoire.EmptyDetails.Curses"), JournalText.Get("Arcana.Journal.Grimoire.EmptyDetails.Rituals"),
            JournalText.Get("Arcana.Journal.Grimoire.EmptyDetails.Abilities"), JournalText.Get("Arcana.Journal.Grimoire.EmptyDetails.Enchantments")
        };

        private static readonly float[] CaptionWidths = { 49f, 60f, 53f, 56f, 65f, 105f };
        private readonly float[] captionWidths = new float[CategoryCount];
        private static readonly Color ActiveTabColor = new Color(0xFFBBC6E2);
        private static readonly Color InactiveTabColor = new Color(0xFFA5C6E6);
        private static readonly Color TextColor = new Color(0xFF0B246E);
        private static readonly Color MutedColor = new Color(0xFF5F78A3);
        private static readonly Color AffordableColor = new Color(0xFF28763C);
        private static readonly Color UnaffordableColor = new Color(0xFFB32C35);
        private const uint EvenRowFill = 0x00000000;
        private const uint OddRowFill = 0x70D2EBF7;
        private const uint HoverRowFill = 0xFFD2EBF7;
        private const uint SelectedRowFill = 0xFFB5D9FA;
        private readonly JournalWindow journal;
        private readonly Button[] tabs = new Button[CategoryCount];
        private readonly Window[] icons = new Window[CategoryCount];
        private readonly Text[] captions = new Text[CategoryCount];
        private readonly Window tableHeader;
        private readonly Window listPanel;
        private readonly Window listBody;
        private readonly Window descriptionPanel;
        private readonly Window descriptionBody;
        private readonly Text descriptionName;
        private readonly Text descriptionMeta;
        private readonly Text descriptionCost;
        private readonly Text descriptionPrompt;
        private readonly Text descriptionText;
        private readonly Button[] sortButtons = new Button[5];
        private readonly Text[] headers = new Text[5];
        private readonly Window[] sortArrows = new Window[5];
        private readonly Window[] sortArrowsDown = new Window[5];
        private readonly Window[] rowBackgrounds = new Window[VisibleRows];
        private readonly Button[] rowButtons = new Button[VisibleRows];
        private readonly Text[] rowNames = new Text[VisibleRows];
        private readonly Text[] rowTiers = new Text[VisibleRows];
        private readonly Text[][] rowIngredients = new Text[VisibleRows][];
        private readonly Text[] inspectorIngredients = new Text[4];
        private readonly Text descriptionDuration;
        private readonly Text descriptionTierValue, descriptionCostValue, descriptionDurationValue;
        private readonly Text ingredientHeading;
        private UiAnimation ingredientRefresh;
        private int lastIngredientRefresh;
        private float ingredientColumnLeft, ingredientColumnWidth;
        private float inspectorIngredientLeft, inspectorIngredientWidth, inspectorIngredientTop;
        private float detailLeft, detailTop, detailWidth;
        private readonly Text[] rowTypes = new Text[VisibleRows];
        private readonly Text[] rowCosts = new Text[VisibleRows];
        private readonly Window scrollTrack;
        private readonly Button scrollThumb;
        private readonly Button upArrow;
        private readonly Button downArrow;
        private readonly Text emptyMessage;
        private readonly List<GrimoireEntry>[] entries = new List<GrimoireEntry>[CategoryCount];
        private readonly List<GrimoireEntry>[] sorted = new List<GrimoireEntry>[CategoryCount];
        private readonly int[] sortColumn = new int[CategoryCount];
        private readonly bool[] descending = new bool[CategoryCount];
        private readonly int[] scrollRow = new int[CategoryCount];
        private readonly string[] selectedIds = new string[CategoryCount];
        private int category;
        private TabFaces tabFaces;
        private bool visible;
        private bool laidOut;
        private bool Enchantments { get { return category == (int)SpellCategory.Enchantment; } }
        private int PageRows { get { return RowsForCategory(category); } }
        private static int RowsForCategory(int index)
        {
            return index == (int)SpellCategory.Enchantment ? EnchantmentRows : VisibleRows;
        }
        private float scrollbarTop;
        private float scrollbarTravel;
        private float scrollbarThumbSize;
        private bool dragging;
        private float dragOffset;
        private float scrollbarLeft;
        private float rowsLeft;
        private float rowsTop;
        private float rowsWidth;
        private int hoverRow = -1;
        private bool hasAvailablePower;
        private float availablePower;

        internal event EventHandler EntriesChanged;

        internal Button[] Tabs { get { return tabs; } }

        internal int GetEntryCount(int index)
        {
            return index < 0 || index >= CategoryCount ? 0 : entries[index].Count;
        }

        internal UIImage GetCategoryIcon(int index)
        {
            if (index < 0 || index >= CategoryCount)
            {
                return null;
            }
            ImageDrawable drawable = icons[index].Drawable as ImageDrawable;
            return drawable == null ? null : drawable.Image;
        }

        internal void UseFaces(TabFaces faces)
        {
            tabFaces = faces;
            tabFaces.Show(category);
        }

        internal static GrimoirePage Create(JournalWindow journal)
        {
            return new GrimoirePage(journal);
        }

        private GrimoirePage(JournalWindow journal)
        {
            this.journal = journal;
            for (int i = 0; i < CategoryCount; i++)
            {
                int index = i;
                entries[i] = new List<GrimoireEntry>();
                sorted[i] = new List<GrimoireEntry>();
                tabs[i] = journal.Button(NativeLayouts.GrimoireFirstTab + (uint)i, "",
                    0f, 0f, 100f, 39f, delegate { Select(index); });
                icons[i] = journal.Control<Window>(NativeLayouts.GrimoireFirstIcon + (uint)i);
                icons[i].IgnoreMouse = true;
                captions[i] = journal.Label(NativeLayouts.GrimoireFirstCaption + (uint)i,
                    Categories[i], 0f, 0f, CaptionWidths[i], 39f);
                captions[i].IgnoreMouse = true;
                captions[i].TextColor = TextColor;
                captions[i].AutoSize(false);
                float measured = captions[i].Area.Width;
                captionWidths[i] = measured > 1f ? (float)Math.Ceiling(measured) : CaptionWidths[i];
            }

            tableHeader = journal.Control<Window>(NativeLayouts.GrimoireTableHeader);
            tableHeader.IgnoreMouse = true;
            listPanel = journal.Control<Window>(NativeLayouts.GrimoireListPanel);
            listBody = journal.Control<Window>(NativeLayouts.GrimoireListBody);
            listBody.IgnoreMouse = true;
            descriptionPanel = journal.Control<Window>(NativeLayouts.GrimoireDescriptionPanel);
            descriptionPanel.IgnoreMouse = true;
            descriptionBody = journal.Control<Window>(NativeLayouts.GrimoireDescriptionBody);
            descriptionBody.IgnoreMouse = true;
            descriptionName = journal.Label(NativeLayouts.GrimoireDescriptionName, "", 0, 0, 100, 22);
            descriptionName.IgnoreMouse = true;
            descriptionName.TextColor = TextColor;
            descriptionMeta = journal.Label(NativeLayouts.GrimoireDescriptionMeta, "", 0, 0, 100, 18);
            descriptionMeta.IgnoreMouse = true;
            descriptionMeta.TextColor = MutedColor;
            descriptionCost = journal.Label(NativeLayouts.GrimoireDescriptionCost, "", 0, 0, 100, 18);
            descriptionCost.IgnoreMouse = true;
            descriptionCost.TextColor = MutedColor;
            descriptionPrompt = journal.Label(NativeLayouts.GrimoireDescriptionPrompt, "", 0, 0, 100, 22);
            descriptionPrompt.IgnoreMouse = true;
            descriptionPrompt.TextColor = MutedColor;
            descriptionText = journal.Label(NativeLayouts.GrimoireDescriptionText, "", 0, 0, 100, 56);
            descriptionText.IgnoreMouse = true;
            descriptionText.TextColor = TextColor;
            ingredientHeading = journal.Label(NativeLayouts.GrimoireDescriptionIngredients,
                JournalText.Get("Arcana.Journal.Grimoire.Details.Ingredients"), 0, 0, 100, 18);
            descriptionDuration = journal.Label(NativeLayouts.GrimoireDescriptionDuration, "", 0, 0, 350, 22);
            descriptionDuration.IgnoreMouse = true;
            descriptionDuration.TextColor = MutedColor;
            descriptionTierValue = journal.Label(NativeLayouts.GrimoireDescriptionTierValue, "", 0, 0, 100, 18);
            descriptionCostValue = journal.Label(NativeLayouts.GrimoireDescriptionCostValue, "", 0, 0, 100, 18);
            descriptionDurationValue = journal.Label(NativeLayouts.GrimoireDescriptionDurationValue, "", 0, 0, 100, 18);
            descriptionTierValue.IgnoreMouse = descriptionCostValue.IgnoreMouse = descriptionDurationValue.IgnoreMouse = true;
            ingredientHeading.IgnoreMouse = true;
            ingredientHeading.TextColor = MutedColor;
            for (int i = 0; i < 4; i++)
            {
                inspectorIngredients[i] = journal.Label(NativeLayouts.GrimoireFirstInspectorIngredient + (uint)i, "", 0, 0, 100, 18);
                inspectorIngredients[i].IgnoreMouse = true;
            }
            uint[] headerIds = { NativeLayouts.GrimoireListTitle,
                NativeLayouts.GrimoireTierHeader, NativeLayouts.GrimoireCostHeader, NativeLayouts.GrimoireTypeHeader, NativeLayouts.GrimoireIngredientsHeader };
            string[] titles = { JournalText.Get("Arcana.Journal.Grimoire.Column.Name"), JournalText.Get("Arcana.Journal.Grimoire.Column.Tier"), JournalText.Get("Arcana.Journal.Grimoire.Column.EnergyCost"), JournalText.Get("Arcana.Journal.Grimoire.Column.Type"), JournalText.Get("Arcana.Journal.Grimoire.Column.Ingredients") };
            for (int i = 0; i < 5; i++)
            {
                int index = i;
                headers[i] = journal.Label(headerIds[i], titles[i], 0, 0, 100, HeaderHeight);
                headers[i].IgnoreMouse = true;
                headers[i].TextColor = TextColor;
                sortArrows[i] = journal.Control<Window>(i == 4 ? NativeLayouts.GrimoireIngredientsSortArrow : i == 3 ? NativeLayouts.GrimoireTypeSortArrow : NativeLayouts.GrimoireFirstSortArrow + (uint)i);
                sortArrows[i].IgnoreMouse = true;
                sortArrowsDown[i] = journal.Control<Window>(i == 4 ? NativeLayouts.GrimoireIngredientsSortDescending : i == 3 ? NativeLayouts.GrimoireTypeSortDescending : NativeLayouts.GrimoireFirstSortDescending + (uint)i);
                sortArrowsDown[i].IgnoreMouse = true;
                sortButtons[i] = journal.Button(i == 4 ? NativeLayouts.GrimoireIngredientsButton : i == 3 ? NativeLayouts.GrimoireTypeButton : NativeLayouts.GrimoireFirstColumnButton + (uint)i,
                    "", 0, 0, 100, HeaderHeight, delegate { SortBy(index); });
            }

            for (int i = 0; i < VisibleRows; i++)
            {
                int row = i;
                rowIngredients[i] = new Text[4];
                for (int ingredient = 0; ingredient < 4; ingredient++)
                {
                    rowIngredients[i][ingredient] = journal.Label(NativeLayouts.GrimoireFirstRowIngredient + (uint)(i * 4 + ingredient), "", 0, 0, 100, RowHeight);
                    rowIngredients[i][ingredient].IgnoreMouse = true;
                }
                uint id = NativeLayouts.GrimoireFirstRow + (uint)(i * 5);
                rowBackgrounds[i] = journal.Control<Window>(id);
                rowBackgrounds[i].IgnoreMouse = true;
                rowButtons[i] = journal.Button(id + 1, "", 0, 0, 100, RowHeight,
                    delegate { SelectRow(row); });
                rowButtons[i].MouseMove += delegate(WindowBase sender, UIMouseEventArgs args)
                {
                    SetHover(row);
                    args.Handled = true;
                };
                rowTypes[i] = journal.Label(NativeLayouts.GrimoireFirstRowType + (uint)i, "", 0, 0, 100, RowHeight);
                rowTypes[i].TextColor = TextColor;
                rowTypes[i].IgnoreMouse = true;
                rowNames[i] = journal.Label(id + 2, "", 0, 0, 100, RowHeight);
                rowTiers[i] = journal.Label(id + 3, "", 0, 0, 100, RowHeight);
                rowCosts[i] = journal.Label(id + 4, "", 0, 0, 100, RowHeight);
                rowNames[i].TextColor = TextColor;
                rowTiers[i].TextColor = TextColor;
                rowCosts[i].TextColor = TextColor;
                rowNames[i].IgnoreMouse = true;
                rowTiers[i].IgnoreMouse = true;
                rowCosts[i].IgnoreMouse = true;
            }
            scrollTrack = journal.Control<Window>(NativeLayouts.GrimoireScrollTrack);
            scrollTrack.IgnoreMouse = false;
            scrollThumb = journal.Button(NativeLayouts.GrimoireScrollThumb, "", 0, 0, ScrollWidth, 28,
                delegate {  });
            upArrow = journal.Button(NativeLayouts.GrimoireScrollUp, "", 0, 0, ScrollWidth, ScrollArrowHeight,
                delegate { ScrollBy(-1); });
            downArrow = journal.Button(NativeLayouts.GrimoireScrollDown, "", 0, 0, ScrollWidth, ScrollArrowHeight,
                delegate { ScrollBy(1); });
            emptyMessage = journal.Label(NativeLayouts.GrimoireEmptyList,
                EmptyMessages[0], 0, 0, 200, 40);
            emptyMessage.TextColor = TextColor;
            emptyMessage.IgnoreMouse = true;

            listPanel.MouseWheel += OnWheel;
            scrollTrack.MouseWheel += OnWheel;
            scrollThumb.MouseWheel += OnWheel;
            upArrow.MouseWheel += OnWheel;
            downArrow.MouseWheel += OnWheel;
            for (int i = 0; i < VisibleRows; i++)
                rowButtons[i].MouseWheel += OnWheel;
            scrollTrack.MouseDown += OnTrackDown;
            scrollThumb.MouseDown += OnThumbDown;
            scrollThumb.MouseMove += OnThumbMove;
            scrollThumb.MouseUp += OnThumbUp;
            journal.RootWindow.MouseUp += OnThumbUp;
            journal.RootWindow.MouseMove += OnRootMove;
            ingredientRefresh = new UiAnimation("Grimoire ingredient refresh", delegate(int elapsed)
            {
                if (!visible || !Enchantments) return false;
                if (elapsed - lastIngredientRefresh >= 1000)
                {
                    lastIngredientRefresh = elapsed;
                    RefreshAffordability();
                }
                return true;
            }, delegate { });
            Select(0);
            Show(false);
        }

        internal void Reset()
        {
            for (int i = 0; i < CategoryCount; i++)
            {
                sortColumn[i] = 0;
                descending[i] = false;
                scrollRow[i] = 0;
                selectedIds[i] = null;
                entries[i].Clear();
            }
            for (int i = 0; i < CategoryCount; i++) SortEntries(i);
            EndDrag();
            Select(0);
        }

        internal void SetAllEntries(List<GrimoireEntry>[] incoming)
        {
            bool changed = false;
            for (int i = 0; i < CategoryCount && i < incoming.Length; i++) changed |= Replace(i, incoming[i]);
            if (changed && EntriesChanged != null) EntriesChanged(this, EventArgs.Empty);
        }

        private bool Replace(int index, IEnumerable<GrimoireEntry> incoming)
        {
            if (index < 0 || index >= CategoryCount) return false;
            List<GrimoireEntry> snapshot = incoming == null ? null : new List<GrimoireEntry>(incoming);
            List<GrimoireEntry> target = entries[index];
            if (SameEntries(target, snapshot)) return false;
            target.Clear();
            if (snapshot != null)
            {
                Dictionary<string, bool> ids = new Dictionary<string, bool>(StringComparer.Ordinal);
                foreach (GrimoireEntry item in snapshot)
                {
                    if (item == null || ids.ContainsKey(item.Id)) continue;
                    ids.Add(item.Id, true);
                    target.Add(item);
                }
            }
            SortEntries(index);
            if (selectedIds[index] != null && !HasEntryWithId(sorted[index], selectedIds[index]))
                selectedIds[index] = null;
            if (index == category) RefreshRows();
            return true;
        }

        private static bool SameEntries(List<GrimoireEntry> current, List<GrimoireEntry> incoming)
        {
            int count = incoming == null ? 0 : incoming.Count;
            if (current.Count != count) return false;
            for (int i = 0; i < count; i++)
            {
                GrimoireEntry first = current[i], second = incoming[i];
                if (second == null || first.Id != second.Id || first.Name != second.Name || first.TierName != second.TierName || first.TierOrder != second.TierOrder
                    || !SameCost(first.EnergyCost, second.EnergyCost) || first.Available != second.Available || first.Description != second.Description || first.ObjectType != second.ObjectType || first.Requirement != second.Requirement || first.Duration != second.Duration || first.Permanent != second.Permanent || first.TierAvailable != second.TierAvailable || first.CostCaption != second.CostCaption || !SameIngredients(first.Ingredients, second.Ingredients)) return false;
            }
            return true;
        }

        private void Select(int index)
        {
            if (index < 0 || index >= CategoryCount) return;
            category = index;
            hoverRow = -1;
            EndDrag();
            for (int i = 0; i < CategoryCount; i++)
            {
                tabs[i].Selected = i == index;
                tabs[i].ShadeColor = i == index ? ActiveTabColor : InactiveTabColor;
                tabs[i].Invalidate();
            }
            if (tabFaces != null) tabFaces.Show(index);
            if (laidOut) Layout();
            RefreshHeader();
            RefreshRows();
            UpdateIngredientPolling();
        }

        private void SortBy(int column)
        {
            if (!visible || column < 0 || column > 4 || (column >= 3 && !Enchantments)) return;
            if (sortColumn[category] == column) descending[category] = !descending[category];
            else { sortColumn[category] = column; descending[category] = false; }
            SortEntries(category);
            int selectedPosition = FindId(sorted[category], selectedIds[category]);
            scrollRow[category] = selectedPosition < 0 ? 0 :
                Math.Min(selectedPosition, Math.Max(0, sorted[category].Count - PageRows));
            RefreshHeader();
            RefreshRows();
            UpdateIngredientPolling();
        }

        private static int FindId(List<GrimoireEntry> list, string id)
        {
            if (id == null) return -1;
            for (int i = 0; i < list.Count; i++)
                if (list[i].Id == id) return i;
            return -1;
        }

        private static bool HasEntryWithId(List<GrimoireEntry> list, string id)
        {
            return FindId(list, id) >= 0;
        }

        private void SortEntries(int index)
        {
            List<GrimoireEntry> original = entries[index];
            List<GrimoireEntry> result = sorted[index];
            result.Clear();
            result.AddRange(original);
            int column = sortColumn[index];
            bool reverse = descending[index];
            Dictionary<string, int> order = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < original.Count; i++) order[original[i].Id] = i;
            result.Sort(delegate(GrimoireEntry first, GrimoireEntry second)
            {
                int comparison;
                if (column == 1) comparison = first.TierOrder.CompareTo(second.TierOrder);
                else if (column == 4) comparison = StringComparer.OrdinalIgnoreCase.Compare(IngredientText(first), IngredientText(second));
                else if (column == 3) comparison = StringComparer.OrdinalIgnoreCase.Compare(first.ObjectType, second.ObjectType);
                else if (column == 2) comparison = first.EnergyCost.CompareTo(second.EnergyCost);
                else comparison = StringComparer.OrdinalIgnoreCase.Compare(first.Name, second.Name);
                if (reverse) comparison = -comparison;
                return comparison != 0 ? comparison : order[first.Id].CompareTo(order[second.Id]);
            });
            int maxScroll = Math.Max(0, result.Count - RowsForCategory(index));
            scrollRow[index] = Math.Max(0, Math.Min(maxScroll, scrollRow[index]));
        }

        private void RefreshHeader()
        {
            for (int i = 0; i < 5; i++)
            {
                bool show = visible && (i < 3 || Enchantments);
                headers[i].Visible = show;
                sortButtons[i].Visible = show;
                bool active = show && i == sortColumn[category];
                sortArrows[i].Visible = active && !descending[category];
                sortArrowsDown[i].Visible = active && descending[category];
            }
        }

        private void RefreshRows()
        {
            ReadAvailablePower();
            RefreshIngredientReadings();
            List<GrimoireEntry> items = sorted[category];
            int first = Math.Max(0, Math.Min(scrollRow[category], Math.Max(0, items.Count - PageRows)));
            scrollRow[category] = first;
            bool hasEntries = items.Count > 0;
            emptyMessage.Caption = EmptyMessages[category];
            emptyMessage.Visible = visible && !hasEntries;
            if (!visible) hoverRow = -1;
            for (int i = 0; i < VisibleRows; i++)
            {
                int index = first + i;
                bool show = visible && i < PageRows && index < items.Count;
                rowBackgrounds[i].Visible = show;
                rowButtons[i].Visible = show;
                rowNames[i].Visible = show;
                rowTiers[i].Visible = show;
                rowCosts[i].Visible = show;
                rowTypes[i].Visible = show && Enchantments;
                PaintIngredients(rowIngredients[i], show ? items[index].Ingredients : null,
                    ingredientColumnLeft, rowsTop + i * RowHeight, ingredientColumnWidth, RowHeight, show && Enchantments, true);
                if (!show) continue;
                GrimoireEntry entry = items[index];
                rowNames[i].Caption = entry.Name;
                rowTypes[i].Caption = entry.ObjectType;
                rowButtons[i].TooltipText = Enchantments ? String.Empty : entry.Requirement;
                rowTiers[i].Caption = entry.TierName;
                rowTiers[i].TextColor = Enchantments ? (entry.TierAvailable ? AffordableColor : UnaffordableColor) : TextColor;
                rowCosts[i].Caption = CostText(entry);
                rowCosts[i].TextColor = ColorForCost(entry);
                rowButtons[i].Selected = entry.Id == selectedIds[category];
                PaintRow(i);
            }
            RefreshDescription();
            RefreshScrollbar();
        }

        private void PaintRow(int slot)
        {
            List<GrimoireEntry> items = sorted[category];
            int index = scrollRow[category] + slot;
            if (slot < 0 || slot >= PageRows || index >= items.Count) return;
            uint fill = items[index].Id == selectedIds[category] ? SelectedRowFill
                : slot == hoverRow ? HoverRowFill
                : index % 2 == 0 ? EvenRowFill : OddRowFill;
            if (rowBackgrounds[slot].FillColor.ARGB != fill)
            {
                rowBackgrounds[slot].FillColor = new Color(fill);
                rowBackgrounds[slot].Invalidate();
            }
        }

        private void SetHover(int slot)
        {
            if (slot == hoverRow) return;
            int previous = hoverRow;
            hoverRow = slot;
            PaintRow(previous);
            PaintRow(slot);
        }

        private static bool SameIngredients(GrimoireIngredient[] first, GrimoireIngredient[] second)
        {
            if (first == null || second == null) return first == second;
            if (first.Length != second.Length) return false;
            for (int i = 0; i < first.Length; i++)
                if (first[i].Id != second[i].Id || first[i].Name != second[i].Name || first[i].Owned != second[i].Owned) return false;
            return true;
        }

        private static string IngredientText(GrimoireEntry entry)
        {
            List<string> names = new List<string>();
            foreach (GrimoireIngredient ingredient in entry.Ingredients) names.Add(ingredient.Name);
            return string.Join(", ", names.ToArray());
        }

        private void RefreshIngredientReadings()
        {
            if (!visible || !Enchantments) return;
            IngredientInventory inventory = IngredientInventory.Read(journal.CurrentActor);
            foreach (GrimoireEntry entry in entries[category])
            {
                string[] ids = new string[entry.Ingredients.Length];
                for (int i = 0; i < ids.Length; i++) ids[i] = entry.Ingredients[i].Id;
                entry.Ingredients = inventory.For(ids);
            }
        }

        private void PaintIngredients(Text[] labels, GrimoireIngredient[] ingredients,
            float left, float top, float width, float height, bool show, bool center)
        {
            float total = 0f;
            int count = ingredients == null ? 0 : Math.Min(labels.Length, ingredients.Length);
            float[] measured = new float[count];
            for (int i = 0; i < labels.Length; i++)
            {
                labels[i].Visible = show && i < count;
                if (!show || i >= count) continue;
                labels[i].Caption = ingredients[i].Name + (i + 1 < count ? "," : "");
                labels[i].TextColor = (Enchantments && ArcanaCheats.FreeEnchanting) || ingredients[i].Owned ? AffordableColor : UnaffordableColor;
                journal.Place(labels[i], left, top, width, height);

                labels[i].AutoSize(false);
                measured[i] = labels[i].Area.Width / journal.LayoutScale + 2f;
                if (!(measured[i] > 2f) || float.IsInfinity(measured[i]) || float.IsNaN(measured[i]))
                    measured[i] = labels[i].Caption.Length * 6.5f + 2f;
                if (i + 1 < count) measured[i] += 4f;
                total += measured[i];
            }
            if (!show) return;
            float fit = total > width ? width / total : 1f;
            float x = left + (center ? Math.Max(0f, (width - total) / 2f) : 0f);
            for (int i = 0; i < count; i++)
            {
                float cellWidth = measured[i] * fit;
                journal.Place(labels[i], x, top, Math.Max(1f, cellWidth), height);
                x += cellWidth;
            }
        }

        private void UpdateIngredientPolling()
        {
            if (ingredientRefresh == null) return;
            if (visible && Enchantments)
            {
                lastIngredientRefresh = 0;
                ingredientRefresh.Start();
            }
            else ingredientRefresh.Stop();
        }

        private float PlaceDetailPair(Text heading, Text value, float left)
        {
            journal.Place(heading, left, detailTop, detailWidth, 18f);
            heading.AutoSize(false);
            float headingWidth = Math.Max(1f, heading.Area.Width / journal.LayoutScale) + 5f;
            journal.Place(heading, left, detailTop, headingWidth, 18f);
            journal.Place(value, left + headingWidth, detailTop, detailWidth, 18f);
            value.AutoSize(false);
            float valueWidth = Math.Max(1f, value.Area.Width / journal.LayoutScale) + 2f;
            journal.Place(value, left + headingWidth, detailTop, valueWidth, 18f);
            return left + headingWidth + valueWidth + DetailMetaGap;
        }

        private void LayoutDescriptionMeta(GrimoireEntry entry)
        {
            if (entry == null) return;
            float left = detailLeft;
            if (!String.IsNullOrEmpty(entry.TierName)) left = PlaceDetailPair(descriptionMeta, descriptionTierValue, left);
            left = PlaceDetailPair(descriptionCost, descriptionCostValue, left);
            if (!String.IsNullOrEmpty(entry.Duration)) left = PlaceDetailPair(descriptionDuration, descriptionDurationValue, left);
            if (Enchantments)
            {
                journal.Place(ingredientHeading, left, detailTop, detailWidth, 18f);
                ingredientHeading.AutoSize(false);
                float headingWidth = Math.Max(1f, ingredientHeading.Area.Width / journal.LayoutScale) + 5f;
                journal.Place(ingredientHeading, left, detailTop, headingWidth, 18f);
                inspectorIngredientLeft = left + headingWidth;
                inspectorIngredientTop = detailTop;
                inspectorIngredientWidth = Math.Max(1f, detailLeft + detailWidth - inspectorIngredientLeft);
            }
        }

        private void RefreshDescription()
        {
            int position = visible ? FindId(sorted[category], selectedIds[category]) : -1;
            GrimoireEntry entry = position < 0 ? null : sorted[category][position];
            descriptionName.Caption = entry == null ? String.Empty : entry.Name;
            descriptionMeta.Caption = JournalText.Get("Arcana.Journal.Grimoire.Details.TierLabel");
            descriptionTierValue.Caption = entry == null ? String.Empty : entry.TierName;
            descriptionTierValue.TextColor = entry == null || !Enchantments ? MutedColor : entry.TierAvailable ? AffordableColor : UnaffordableColor;
            descriptionCost.Caption = JournalText.Get("Arcana.Journal.Grimoire.Details.CostLabel");
            descriptionCostValue.Caption = entry == null ? String.Empty : CostText(entry);
            descriptionCostValue.TextColor = entry == null ? MutedColor : ColorForCost(entry);
            descriptionText.Caption = entry == null ? String.Empty
                : Enchantments || category == (int)SpellCategory.Ability ? entry.Description : ShortenDescription(entry.Description);
            descriptionText.TooltipText = entry == null || Enchantments ? String.Empty : entry.Requirement;
            ingredientHeading.Visible = visible && Enchantments && entry != null;
            descriptionDuration.Caption = JournalText.Get("Arcana.Journal.Grimoire.Details.DurationLabel");
            descriptionDuration.Visible = visible && entry != null && !String.IsNullOrEmpty(entry.Duration);
            descriptionDurationValue.Caption = entry == null ? String.Empty : entry.Duration;
            descriptionDurationValue.TextColor = AffordableColor;
            descriptionDurationValue.Visible = descriptionDuration.Visible;
            descriptionCostValue.Visible = visible && entry != null;
            descriptionTierValue.Visible = visible && entry != null && !String.IsNullOrEmpty(entry.TierName);
            LayoutDescriptionMeta(entry);
            PaintIngredients(inspectorIngredients, entry == null ? null : entry.Ingredients,
                inspectorIngredientLeft, inspectorIngredientTop, inspectorIngredientWidth, 18f, visible && Enchantments && entry != null, false);
            bool hint = visible && entry == null;
            descriptionPrompt.Caption = sorted[category].Count == 0 ? EmptyPrompts[category] : SelectPrompts[category];
            descriptionPrompt.Visible = hint;
            descriptionName.Visible = visible && entry != null;
            descriptionMeta.Visible = visible && entry != null && !String.IsNullOrEmpty(entry.TierName);
            descriptionCost.Visible = visible && entry != null;
            descriptionText.Visible = visible && entry != null;
        }

        internal void RefreshAffordability()
        {
            if (!visible) return;
            ReadAvailablePower();
            RefreshIngredientReadings();
            List<GrimoireEntry> items = sorted[category];
            for (int i = 0; i < VisibleRows; i++)
            {
                int index = scrollRow[category] + i;
                if (index >= items.Count) break;
                rowCosts[i].TextColor = ColorForCost(items[index]);
                PaintIngredients(rowIngredients[i], items[index].Ingredients, ingredientColumnLeft,
                    rowsTop + i * RowHeight, ingredientColumnWidth, RowHeight, i < PageRows && Enchantments, true);
            }
            RefreshDescription();
        }

        private void ReadAvailablePower()
        {
            hasAvailablePower = false;
            Sim actor = journal.CurrentActor;
            if (!MagicCasters.IsCaster(actor) || actor.Motives == null) return;
            availablePower = MagicCasters.AvailablePower(actor, MagicCasters.ReadRules(actor));
            hasAvailablePower = true;
        }

        private Color ColorForCost(GrimoireEntry entry)
        {
            if (entry.Available.HasValue) return entry.Available.Value ? AffordableColor : UnaffordableColor;
            if (!hasAvailablePower || float.IsNaN(entry.EnergyCost)) return TextColor;
            return entry.EnergyCost <= availablePower + 0.005f ? AffordableColor : UnaffordableColor;
        }

        private static string CostText(GrimoireEntry entry)
        {
            if (!String.IsNullOrEmpty(entry.CostCaption)) return entry.CostCaption;
            return float.IsNaN(entry.EnergyCost) ? JournalText.Get("Arcana.Common.UnavailableValue")
                : MagicCostRules.Number(entry.EnergyCost);
        }

        private static bool SameCost(float first, float second)
        {
            return first == second || (float.IsNaN(first) && float.IsNaN(second));
        }

        private static string ShortenDescription(string text)
        {
            if (String.IsNullOrEmpty(text) || text.Length <= MaxDescriptionLength) return text ?? String.Empty;
            string ellipsis = JournalText.Get("Arcana.Common.Ellipsis");
            return text.Substring(0, Math.Max(0, MaxDescriptionLength - ellipsis.Length)) + ellipsis;
        }

        private void OnRootMove(WindowBase sender, UIMouseEventArgs args)
        {
            if (hoverRow < 0) return;
            float x, y;
            if (journal.TryGetCursor(out x, out y))
            {
                float top = rowsTop + hoverRow * RowHeight;
                if (x >= rowsLeft && x < rowsLeft + rowsWidth && y >= top && y < top + RowHeight) return;
            }
            SetHover(-1);
        }

        private void SelectRow(int row)
        {
            int index = scrollRow[category] + row;
            if (index < 0 || index >= sorted[category].Count) return;
            selectedIds[category] = sorted[category][index].Id;
            RefreshRows();
        }

        private void ScrollBy(int delta)
        {
            int maxScroll = Math.Max(0, sorted[category].Count - PageRows);
            scrollRow[category] = Math.Max(0, Math.Min(maxScroll, scrollRow[category] + delta));
            RefreshRows();
        }

        private void RefreshScrollbar()
        {
            int max = GetMaxScroll();
            bool scrollable = visible && max > 0;
            scrollTrack.Visible = scrollable;
            upArrow.Visible = scrollable;
            downArrow.Visible = scrollable;
            scrollThumb.Visible = scrollable;
            upArrow.Enabled = scrollable && scrollRow[category] > 0;
            downArrow.Enabled = scrollable && scrollRow[category] < max;
            JournalTheme.TintArrow(upArrow, upArrow.Enabled);
            JournalTheme.TintArrow(downArrow, downArrow.Enabled);
            if (!scrollable)
            {
                EndDrag();
                return;
            }
            float trackHeight = PageRows * RowHeight - 2f * ScrollArrowHeight;
            scrollbarThumbSize = Math.Max(24f, trackHeight * PageRows / (float)sorted[category].Count);
            scrollbarTravel = Math.Max(1f, trackHeight - scrollbarThumbSize);
            journal.Place(scrollThumb, scrollbarLeft, GetThumbTop(max), ScrollWidth, scrollbarThumbSize);
        }

        private void OnWheel(WindowBase sender, UIMouseEventArgs args)
        {
            int delta = args.MouseWheelDelta;
            if (!visible || dragging || delta == 0) return;
            ScrollBy(delta > 0 ? -WheelRows : WheelRows);
            args.Handled = true;
        }

        private void OnThumbDown(WindowBase sender, UIMouseEventArgs args)
        {
            float y;
            if (!visible || !journal.TryGetCursorY(out y)) return;
            dragging = true;
            dragOffset = y - GetThumbTop(GetMaxScroll());
            UIManager.SetCaptureTarget(InputContext.kICMouse, scrollThumb);
            args.Handled = true;
        }

        private void OnTrackDown(WindowBase sender, UIMouseEventArgs args)
        {
            float y;
            if (!visible || dragging || GetMaxScroll() == 0 || !journal.TryGetCursorY(out y)) return;
            ScrollBy(y < GetThumbTop(GetMaxScroll()) ? -PageRows : PageRows);
            args.Handled = true;
        }

        private void OnThumbMove(WindowBase sender, UIMouseEventArgs args)
        {
            float y;
            if (!dragging) return;
            if (!visible || UIManager.GetCaptureTarget(InputContext.kICMouse) != scrollThumb)
            {
                dragging = false;
                return;
            }
            if (!journal.TryGetCursorY(out y)) return;
            int max = GetMaxScroll();
            float fraction = (y - dragOffset - scrollbarTop - ScrollArrowHeight) / scrollbarTravel;
            int target = Math.Max(0, Math.Min(max, (int)Math.Round(fraction * max)));
            if (target != scrollRow[category])
            {
                scrollRow[category] = target;
                RefreshRows();
            }
            args.Handled = true;
        }

        private void OnThumbUp(WindowBase sender, UIMouseEventArgs args)
        {
            EndDrag();
        }

        private void EndDrag()
        {
            if (!dragging) return;
            dragging = false;
            if (scrollThumb != null && !scrollThumb.Disposed)
                UIManager.ReleaseCapture(InputContext.kICMouse, scrollThumb);
        }

        internal void Release()
        {
            EndDrag();
            if (ingredientRefresh != null) ingredientRefresh.Stop();
        }

        private int GetMaxScroll()
        {
            return Math.Max(0, sorted[category].Count - PageRows);
        }

        private float GetThumbTop(int max)
        {
            return scrollbarTop + ScrollArrowHeight +
                scrollbarTravel * scrollRow[category] / (float)Math.Max(1, max);
        }

        internal void Show(bool show)
        {
            visible = show;
            for (int i = 0; i < CategoryCount; i++)
            {
                tabs[i].Visible = show;
                icons[i].Visible = show;
                captions[i].Visible = show;
            }
            tableHeader.Visible = show;
            listPanel.Visible = show;
            listBody.Visible = show;
            descriptionPanel.Visible = show;
            descriptionBody.Visible = show;
            descriptionName.Visible = show;
            descriptionText.Visible = show;
            descriptionMeta.Visible = false;
            descriptionCost.Visible = false;
            descriptionPrompt.Visible = false;
            for (int i = 0; i < 5; i++)
            {
                headers[i].Visible = show;
                sortButtons[i].Visible = show;
            }
            RefreshHeader();
            RefreshRows();
            UpdateIngredientPolling();
        }

        internal void Layout()
        {
            laidOut = true;
            const float margin = WindowGeometry.ContentLeft + WindowGeometry.ContentInset;
            const float gap = 8f;
            float paneWidth = WindowGeometry.ContentWidth - 2f * WindowGeometry.ContentInset;
            float tabWidth = (paneWidth - (CategoryCount - 1) * gap) / CategoryCount;
            for (int position = 0; position < CategoryCount; position++)
            {
                int i = CategoryOrder[position];
                float x = margin + position * (tabWidth + gap);
                journal.Place(tabs[i], x, TabTop, tabWidth, 39f);
                float captionWidth = Math.Min(captionWidths[i], tabWidth - IconSize - IconGap - 8f);
                float combined = IconSize + IconGap + captionWidth;
                float groupX = x + (tabWidth - combined) / 2f;
                journal.Place(icons[i], groupX, TabTop + 6.5f, IconSize, IconSize);
                journal.Place(captions[i], groupX + IconSize + IconGap,
                    TabTop, captionWidth, 39f);
            }
            float paneHeight = PaneHeight - (VisibleRows - PageRows) * RowHeight;
            float descriptionHeight = DescriptionHeight + (VisibleRows - PageRows) * RowHeight;
            float headY = PaneTop;
            float listTop = headY;
            float bodyTop = headY + HeaderHeight - 1f;
            float tableWidth = paneWidth - ScrollWidth - ScrollGap;
            float outlineLeft = margin - OutlineInset;
            float outlineWidth = tableWidth + 2f * OutlineInset;
            float outlineHeight = PaneTop + paneHeight + OutlineBottomExtra - listTop;
            journal.Place(listPanel, outlineLeft, listTop, outlineWidth, outlineHeight);
            journal.Place(listBody, outlineLeft + 1f, bodyTop, outlineWidth - 2f, PaneTop + paneHeight + OutlineBottomExtra - bodyTop - 1f);

            float headerX = margin;
            journal.Place(tableHeader, headerX, headY + 1f, tableWidth, HeaderHeight - 1f);
            scrollbarLeft = margin + paneWidth - ScrollWidth;
            float usableWidth = tableWidth;
            float typeWidth = Enchantments ? usableWidth * 0.11f : 0f;
            float ingredientsWidth = Enchantments ? usableWidth * 0.39f : 0f;
            float nameWidth = usableWidth * (Enchantments ? 0.25f : 0.57f);
            float tierWidth = usableWidth * (Enchantments ? 0.12f : 0.20f);
            float costWidth = usableWidth - nameWidth - tierWidth - typeWidth - ingredientsWidth;
            float[] starts = { headerX, headerX + nameWidth + typeWidth, headerX + nameWidth + typeWidth + tierWidth, headerX + nameWidth, headerX + nameWidth + typeWidth + tierWidth + costWidth };
            float[] widths = { nameWidth, tierWidth, costWidth, typeWidth, ingredientsWidth };
            ingredientColumnLeft = starts[4] + 4f;
            ingredientColumnWidth = Math.Max(1f, ingredientsWidth - 8f);
            for (int i = 0; i < 5; i++)
            {
                if (i >= 3 && !Enchantments) continue;
                float cellWidth = widths[i];
                journal.Place(sortButtons[i], starts[i], headY, cellWidth, HeaderHeight);
                journal.Place(headers[i], starts[i], headY, cellWidth, HeaderHeight);
                journal.Place(sortArrows[i], starts[i], headY, cellWidth - 3f, HeaderHeight);
                journal.Place(sortArrowsDown[i], starts[i], headY, cellWidth - 3f, HeaderHeight);
            }
            float rowsY = headY + HeaderHeight;
            rowsLeft = headerX + 1f;
            rowsTop = rowsY;
            rowsWidth = usableWidth - 2f;
            for (int i = 0; i < VisibleRows; i++)
            {
                float y = rowsY + i * RowHeight;
                journal.Place(rowBackgrounds[i], rowsLeft, y, rowsWidth, RowHeight);
                journal.Place(rowButtons[i], rowsLeft, y, rowsWidth, RowHeight);
                journal.Place(rowNames[i], headerX + 4f, y, nameWidth - 8f, RowHeight);
                journal.Place(rowTypes[i], starts[3], y, Math.Max(1f, typeWidth), RowHeight);
                journal.Place(rowTiers[i], starts[1], y, tierWidth, RowHeight);
                journal.Place(rowCosts[i], starts[2], y, costWidth, RowHeight);
            }
            scrollbarTop = rowsY;
            float downY = rowsY + PageRows * RowHeight - ScrollArrowHeight;
            journal.Place(upArrow, scrollbarLeft, rowsY, ScrollWidth, ScrollArrowHeight);
            journal.Place(scrollTrack, scrollbarLeft, rowsY + ScrollArrowHeight,
                ScrollWidth, PageRows * RowHeight - 2f * ScrollArrowHeight);
            journal.Place(downArrow, scrollbarLeft, downY, ScrollWidth, ScrollArrowHeight);
            journal.Place(emptyMessage, headerX + 5f,
                rowsY + (PageRows * RowHeight - 40f) / 2f,
                nameWidth - 10f, 40f);

            float descriptionTop = PaneTop + paneHeight + DescriptionGap;
            journal.Place(descriptionPanel, outlineLeft, descriptionTop, outlineWidth, descriptionHeight);
            journal.Place(descriptionBody, outlineLeft + 1f, descriptionTop + 1f, outlineWidth - 2f, descriptionHeight - 2f);
            journal.Place(descriptionName, margin + 14f, descriptionTop + 8f, tableWidth - 28f, 22f);
            detailLeft = margin + 14f;
            detailTop = descriptionTop + 32f;
            detailWidth = tableWidth - 28f;
            journal.Place(descriptionText, margin + 14f, descriptionTop + 56f, tableWidth - 28f, descriptionHeight - 64f);
            journal.Place(descriptionPrompt, margin + 14f, descriptionTop, tableWidth - 28f, descriptionHeight);
            RefreshRows();
        }
    }
}
