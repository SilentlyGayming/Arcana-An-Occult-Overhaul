namespace SupernaturalExpanded.Journal
{
    using global::System;

    internal static class ActionMenuRules
    {
        internal static bool MagicalType(string name)
        {
            if (String.IsNullOrEmpty(name)) return false;
            if (name.StartsWith("Sims3.Gameplay.", StringComparison.Ordinal))
                return name.IndexOf("Fairy", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Genie", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("+ICanFly+", StringComparison.Ordinal) >= 0
                    || name.IndexOf("ConjureApple", StringComparison.Ordinal) >= 0
                    || name.IndexOf("MagicWand+", StringComparison.Ordinal) >= 0;
            if (!name.StartsWith("SupernaturalExpanded.Journal.", StringComparison.Ordinal)) return false;
            foreach (string key in new string[] { "Fairy", "Genie", "WitchSimCast", "TargetSpell", "NativeSpellCast", "KnowledgeSpellDefinition",
                "InnateAbilityDefinition", "StudySpells", "OpenGrimoire", "ResearchEnchantments", "LampRetreat", "GrantWish", "HeartsDesire", "DelicateCasting", "AbsorbEmotion",
                "ManifestSeed", "BottleEmotion", "DrinkBottledEmotion", "ProjectEmotion", "EnchantedGrove", "InfluenceRelationship", "TwistFortune", "LastingFeelings" })
                if (name.IndexOf(key, StringComparison.Ordinal) >= 0) return true;
            return false;
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.SimIFace;

    // Menu-size assets prepared from the Journal artwork with proper alpha filtering.
    // No native trait-name lookups or life-state image scaling in the tiny menu slot.
    internal static class OccultActionIcons
    {
        internal static ResourceKey For(Sim actor)
        {
            CasterKind kind;
            if (!MagicCasters.TryKind(actor, out kind)) return new ResourceKey();
            ulong image = kind == CasterKind.Genie ? OccultAssetData.GenieActionIcon
                : kind == CasterKind.Fairy ? OccultAssetData.FairyActionIcon : OccultAssetData.WitchActionIcon;
            return new ResourceKey(image, 0x2F7D0004, 0);
        }
        internal static ThumbnailKey Thumbnail(Sim actor)
        { return new ThumbnailKey(For(actor), ThumbnailSize.Large); }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;
    using global::Sims3.UI.Hud;

    // The game draws a pie-menu icon only from each MenuItem's mIconStyle and mIconKey
    // (PieMenu.SetupIcon), and sizes the button for that icon (PieMenu.SetupButton).
    // Arcana gives every magical entry its species icon there, then lets the game lay
    // the level out again, so icon, width, spacing and side are all native.
    internal static class OccultPieMenu
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo Current = typeof(Sims3.UI.Hud.PieMenu).GetField("mCurrent", Members);
        private static readonly FieldInfo Positions = typeof(Sims3.UI.Hud.PieMenu).GetField("mPositionStack", Members);
        private static readonly FieldInfo PositionTop = typeof(Sims3.UI.Hud.PieMenu).GetField("mPositionStackPtr", Members);
        private static readonly FieldInfo Buttons = typeof(Sims3.UI.Hud.PieMenu).GetField("mItemButtons", Members);
        private static readonly MethodInfo Layout = typeof(Sims3.UI.Hud.PieMenu).GetMethod("SetupPieMenuButtons", Members,
            null, new Type[] { typeof(MenuItem), typeof(Vector2), typeof(bool) }, null);
        private const int ReturnButton = 12;
        private static WindowBase observed;
        private static MenuItem laidOut;
        private static bool busy;

        internal static void Start()
        {
            Stop();
            Sims3.UI.Hud.PieMenu.MenuItemHighlighted += OnHighlight;
            observed = UIManager.GetMainWindow();
            if (observed != null) observed.Tick += OnTick;
        }

        internal static void Stop()
        {
            Sims3.UI.Hud.PieMenu.MenuItemHighlighted -= OnHighlight;
            if (observed != null && !observed.Disposed) observed.Tick -= OnTick;
            observed = null;
            laidOut = null;
        }

        private static bool Magical(MenuItem item, int depth)
        {
            if (item == null || depth > 8) return false;
            InteractionObjectPair pair = item.mTag as InteractionObjectPair;
            if (pair != null)
            {
                InteractionDefinition definition = pair.InteractionDefinition;
                if (definition == null) return false;
                if (ActionMenuRules.MagicalType(definition.GetType().FullName)) return true;
                return FairyMenuRules.IsFairyAction(definition.GetType().FullName, FairyMenu.ActionKey(definition));
            }
            Sim actor = Sim.ActiveActor;
            if (item.mName == JournalText.Get("Arcana.Fairy.Menu")
                || actor != null && item.mName == GenieMenu.Root(actor.IsFemale)) return true;
            if (item.ChildCount == 0) return false;
            foreach (MenuItem child in item) if (!Magical(child, depth + 1)) return false;
            return true;
        }

        // Styles whose single icon slot Arcana may take. Opportunity keeps its colors,
        // Posture and Online keep their meaning.
        private static bool Replaceable(MenuItem.IconStyle style)
        {
            return style == MenuItem.IconStyle.None || style == MenuItem.IconStyle.Trait
                || style == MenuItem.IconStyle.CustomThumbnail || style == MenuItem.IconStyle.Immediate;
        }

        private static void OnHighlight(MenuItem item, bool focused) { OnTick(null, null); }

        private static void OnTick(WindowBase sender, UIEventArgs args)
        {
            if (busy) return;
            try
            {
                Sims3.UI.Hud.PieMenu menu = Sims3.UI.Hud.PieMenu.Instance;
                if (menu == null || !menu.Visible) { laidOut = null; return; }
                MenuItem level = Current == null ? null : Current.GetValue(menu) as MenuItem;
                if (level == null || Object.ReferenceEquals(level, laidOut)) return;
                laidOut = level;
                CasterKind kind;
                Sim actor = Sim.ActiveActor;
                if (!MagicCasters.TryKind(actor, out kind) || Layout == null || Positions == null || PositionTop == null) return;
                ResourceKey icon = OccultActionIcons.For(actor);

                // Immediate only decides the click sound in PieMenu.SelectItem, so it is
                // switched to Trait for the layout pass and handed back afterwards.
                List<MenuItem> immediate = new List<MenuItem>();
                bool changed = false;
                foreach (MenuItem child in level)
                {
                    if (!Magical(child, 0) || !Replaceable(child.mIconStyle)) continue;
                    if (child.mIconStyle == MenuItem.IconStyle.Immediate) immediate.Add(child);
                    if (child.mIconStyle != MenuItem.IconStyle.Trait || child.mIconKey != icon) changed = true;
                    child.mIconStyle = MenuItem.IconStyle.Trait;
                    child.mIconKey = icon;
                }
                if (!changed) return;
                busy = true;
                try { Relayout(menu, level); }
                finally
                {
                    foreach (MenuItem child in immediate) child.mIconStyle = MenuItem.IconStyle.Immediate;
                    busy = false;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Occult pie-menu presentation", error); }
        }

        // Runs the game's own layout for this level again at the position it already chose.
        // The layout pushes a position; stepping the stack back first makes it overwrite the
        // current entry with the same value, so Back navigation is unchanged.
        private static void Relayout(Sims3.UI.Hud.PieMenu menu, MenuItem level)
        {
            Vector2[] stack = Positions.GetValue(menu) as Vector2[];
            int top = (int)PositionTop.GetValue(menu);
            if (stack == null || top < 0 || top >= stack.Length) return;
            Window[] buttons = Buttons == null ? null : Buttons.GetValue(menu) as Window[];
            bool keepReturn = buttons != null && buttons.Length > ReturnButton && buttons[ReturnButton] != null
                && buttons[ReturnButton].Visible;
            PositionTop.SetValue(menu, top - 1);
            try { Layout.Invoke(menu, new object[] { level, stack[top], keepReturn }); }
            finally { PositionTop.SetValue(menu, top); }
        }
    }
}
