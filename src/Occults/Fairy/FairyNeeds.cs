namespace SupernaturalExpanded.Journal
{
    using System;
    using System.Reflection;
    using Sims3.Gameplay.ActorSystems;
    using Sims3.Gameplay.Actors;
    using Sims3.Gameplay.Autonomy;
    using Sims3.Gameplay;

    // Native PlantSim behaviour: DisableMotive freezes at its ideal value, clears
    // decay arrows and blocks changes. Persist only our ownership, not native tunings.
    internal static class FairyNeeds
    {
        private static readonly CommodityKind[] Held = { CommodityKind.Hunger, CommodityKind.Bladder };
        private static readonly FieldInfo Disabled = typeof(Motive).GetField("mInstanceDisabled", NativeReflection.Instance);
        private static readonly FieldInfo Decay = typeof(Motive).GetField("mInstanceHasDecay", NativeReflection.Instance);
        internal static bool Active(Sim sim)
        {
            return sim != null && !sim.HasBeenDestroyed && sim.SimDescription != null && FairyPower.IsFairy(sim)
                && FairyPerkLayer.Read(FairyProgressStore.Ledger.ReadCommitted(sim.SimDescription.SimDescriptionId)).Feeling;
        }
        internal static void RefreshAll() { RefreshAll(Queries.GetObjects<Sim>()); }
        internal static void RefreshAll(Sim[] sims)
        {
            foreach (Sim sim in sims) Refresh(sim);
        }
        internal static void Refresh(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || sim.Motives == null) return;
            bool active = Active(sim);
            SpellKnowledgeSkill state = FairyPower.Read(sim.SimDescription, active);
            if (state == null) return;
            foreach (CommodityKind kind in Held)
            {
                Motive motive = sim.Motives.GetMotive(kind);
                if (motive == null) continue;
                string key = "fairy_needs_owned_" + kind;
                float owned = state.Value(key);
                bool disabled = (bool)NativeReflection.Field(Disabled, motive, "Motive.mInstanceDisabled");
                if (active)
                {
                    if (owned == 0f && !disabled)
                    {
                        bool decays = (bool)NativeReflection.Field(Decay, motive, "Motive.mInstanceHasDecay");
                        state.SetValue(key, decays ? 1f : 2f);
                    }
                    if (!disabled)
                    {
                        sim.Motives.DisableMotive(kind);
                        ClearDistress(sim, kind);
                    }
                }
                else if (owned != 0f)
                {
                    // Other native occults keep their own disabling. A perk refund
                    // must not turn a PlantSim's or mummy's needs back on.
                    bool native = sim.SimDescription.IsPlantSim || (kind == CommodityKind.Bladder && sim.SimDescription.IsMummy);
                    if (!native)
                    {
                        sim.Motives.EnableMotive(kind);
                        if (owned == 2f) sim.Motives.FreezeDecay(kind, false);
                    }
                    state.SetValue(key, 0f);
                }
            }
        }
        private static void ClearDistress(Sim sim, CommodityKind kind)
        {
            if (sim.BuffManager == null) return;
            BuffNames[] buffs = kind == CommodityKind.Hunger
                ? new[] { BuffNames.Hungry, BuffNames.VeryHungry, BuffNames.Starving }
                : new[] { BuffNames.HasToPee, BuffNames.ReallyHasToPee };
            foreach (BuffNames id in buffs) sim.BuffManager.RemoveElement(id);
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using System;
    using System.Reflection;
    using Sims3.Gameplay;
    using Sims3.Gameplay.Actors;
    using Sims3.SimIFace;
    using Sims3.UI;
    using Sims3.UI.Hud;

    // Each bar gets an Arcana-owned layout instance. Native cover controls are read
    // only for their current geometry; never shown, hidden or edited.
    internal sealed class FairyNeedsHud : IDisposable
    {
        private static readonly Type PanelType = typeof(HudController).Assembly.GetType("Sims3.UI.Hud.MotivesPanel");
        private static readonly MethodInfo PanelInstance = NativeReflection.Getter(PanelType, "Instance", NativeReflection.Static);
        private static readonly FieldInfo Hunger = PanelType.GetField("mHungerPlantSimWraps", NativeReflection.Instance);
        private static readonly FieldInfo Bladder = PanelType.GetField("mBladderPlantSimWraps", NativeReflection.Instance);
        private Cover hunger, bladder;
        private readonly FairyNeedColors colors = new FairyNeedColors();
        internal void Update(IHudModel model)
        {
            object panel = NativeReflection.Call(PanelInstance, null, null, "MotivesPanel.Instance");
            SimInfo info = model == null ? null : model.GetCurrentSimInfo();
            Sim sim = info == null ? null : GlobalFunctions.ConvertGuidToObject<Sim>(info.mGuid);
            FairyNeeds.Refresh(sim);
            colors.Update(panel, sim != null && FairyPower.IsFairy(sim));
            if (panel == null || !FairyNeeds.Active(sim)) { ReleaseCovers(); return; }
            Window h = NativeReflection.Field(Hunger, panel, "MotivesPanel.mHungerPlantSimWraps") as Window;
            Window b = NativeReflection.Field(Bladder, panel, "MotivesPanel.mBladderPlantSimWraps") as Window;
            if (h == null || b == null || h.Disposed || b.Disposed || h.Parent == null || b.Parent == null)
            { ReleaseCovers(); return; }
            if (hunger == null || !hunger.Matches(h) || bladder == null || !bladder.Matches(b))
            {
                ReleaseCovers();
                try
                {
                    hunger = new Cover(h, "Arcana.Fairy.Needs.Hunger");
                    bladder = new Cover(b, "Arcana.Fairy.Needs.Bladder");
                }
                catch { ReleaseCovers(); throw; }
            }
            hunger.Show(); bladder.Show();
        }
        public void Dispose()
        {
            try { ReleaseCovers(); } finally { colors.Dispose(); }
        }
        private void ReleaseCovers()
        {
            try { if (hunger != null) hunger.Dispose(); }
            finally { if (bladder != null) bladder.Dispose(); hunger = null; bladder = null; }
        }
        private sealed class Cover : IDisposable
        {
            private readonly Window template;
            private readonly Layout layout;
            private readonly Window root, dust;
            private readonly ImageDrawable dustDrawing;
            private readonly string message;
            private bool disposed;
            private readonly bool dustAvailable;
            internal Cover(Window source, string key)
            {
                template = source; message = JournalText.Get(key);
                try
                {
                    layout = UIManager.LoadLayoutAndAddToWindow(NativeLayouts.Key(NativeLayouts.FairyNeedsCover), source.Parent);
                    root = NativeLayouts.Root<Window>(layout, NativeLayouts.FairyNeedsCover);
                    root.Visible = false;
                    dust = NativeLayouts.Require<Window>(root, NativeLayouts.FairyNeedsDust);
                    dustDrawing = dust.Drawable as ImageDrawable;
                    if (dustDrawing == null)
                        throw new InvalidOperationException("Fairy dust cover image slot is unavailable.");
                    ResourceKey art = new ResourceKey(ResourceUtils.HashString64("SupernaturalExpandedFairyNeedsDustCover"), 0x2F7D0004, 0);
                    if (World.ResourceExists(art))
                    {
                        UIImage loaded = UIManager.LoadUIImage(art);
                        if (NativeUi.HasImage(loaded)) { dustDrawing.Image = loaded; dustAvailable = true; }
                    }
                    // The native bar and its tooltip are never modified.
                    dust.IgnoreMouse = true;
                    root.TooltipText = message;
                }
                catch { Dispose(); throw; }
            }
            internal bool Matches(Window source)
            { return !disposed && source == template && !root.Disposed && root.Parent == source.Parent; }
            internal void Show()
            {
                if (disposed || root.Disposed || template.Disposed) return;
                root.Area = template.Area;
                Rect local = new Rect(0f, 0f, root.Area.Width, root.Area.Height);
                dust.Area = local;
                bool visible = dustAvailable && NativeUi.HasImage(dustDrawing.Image);
                dust.Visible = visible;
                root.TooltipText = message;
                root.Visible = visible;
                root.MoveToFront();
            }
            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                // Shutdown only our own layout, including when its parent was already
                // destroyed by a HUD rebuild. Never restore or toggle EA controls.
                NativeLayouts.Release(layout, root != null && root.Disposed);
            }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using System;
    using System.Collections.Generic;
    using System.Reflection;
    using Sims3.SimIFace;
    using Sims3.UI;
    using Sims3.UI.Hud;

    // Per-window tint only. No native MotiveInfo, tuning, layout or texture is
    // replaced. Native updates may repaint these fills, so run after HUD refresh.
    internal sealed class FairyNeedColors : IDisposable
    {
        private static readonly Type PanelType = typeof(HudController).Assembly.GetType("Sims3.UI.Hud.MotivesPanel");
        private static readonly Type BarType = PanelType.GetNestedType("MotiveBar", BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo Bars = PanelType.GetField("mMotiveBars", NativeReflection.Instance);
        private static readonly FieldInfo Foreground = BarType.GetField("mForegroundFillWin", NativeReflection.Instance);
        private readonly Dictionary<Window, Color> originals = new Dictionary<Window, Color>();
        private uint applied;
        internal void Update(object panel, bool fairy)
        {
            if (panel == null || !fairy) { Dispose(); return; }
            uint accent = OccultAssetData.Accent(OccultTypes.Fairy);
            Array bars = NativeReflection.Field(Bars, panel, "MotivesPanel.mMotiveBars") as Array;
            if (bars == null) { Dispose(); return; }
            List<Window> present = new List<Window>();
            foreach (object bar in bars)
            {
                if (bar == null) continue;
                Window fill = NativeReflection.Field(Foreground, bar, "MotiveBar.mForegroundFillWin") as Window;
                if (fill == null || fill.Disposed) continue;
                present.Add(fill);
                // Capture the latest native health/motive color before our tint, so
                // selection changes never restore an obsolete red/green snapshot.
                if (!originals.ContainsKey(fill) || fill.ShadeColor.ARGB != applied)
                    originals[fill] = fill.ShadeColor;
                fill.ShadeColor = new Color(accent);
            }
            List<Window> gone = new List<Window>();
            foreach (KeyValuePair<Window, Color> pair in originals)
                if (!present.Contains(pair.Key)) { Restore(pair.Key, pair.Value); gone.Add(pair.Key); }
            foreach (Window fill in gone) originals.Remove(fill);
            applied = accent;
        }
        private void Restore(Window fill, Color color)
        {
            // A fresh native repaint wins; don't overwrite another Sim's UI update.
            if (!fill.Disposed && fill.ShadeColor.ARGB == applied) fill.ShadeColor = color;
        }
        public void Dispose()
        {
            foreach (KeyValuePair<Window, Color> pair in originals) Restore(pair.Key, pair.Value);
            originals.Clear(); applied = 0;
        }
    }
}
