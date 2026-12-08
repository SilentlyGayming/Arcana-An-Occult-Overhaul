namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Reflection;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Interfaces;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;
    using global::Sims3.UI.Hud;

    // Native object/InventoryItemWin tooltips implement ITooltippable directly and bypass
    // WindowBase.CreateTooltipCallbackFunction. Extend a matching native tooltip first;
    // show a fallback only for objects that have no native tooltip.
    internal static class EnchantmentHoverTips
    {
        private static WindowBase observed;
        private static GameObject hovered;
        private static ulong hoveredId;
        private static int nextCheck, entered, lastText, nextContext, nextInventoryFallback;
        private static WindowBase fallbackCell;
        private static ulong fallbackId;
        private static bool fallbackHadNativePanel;
        private static Vector2 fallbackMouse;
        private static SimpleTextTooltip tooltip;
        private static string shownText, shownDetails, itemName, fallbackText;

        internal static void Start()
        {
            Stop();
            nextCheck = nextContext = nextInventoryFallback = System.Environment.TickCount;
            EnchantmentTooltipMerge.Start();
            observed = UIManager.GetMainWindow();
            if (observed != null) observed.Tick += OnTick;
        }

        internal static void Stop()
        {
            if (observed != null && !observed.Disposed) observed.Tick -= OnTick;
            observed = null;
            Reset();
            EnchantmentTooltipMerge.Stop();
            nextCheck = 0;
            fallbackCell = null; fallbackId = 0UL;
        }

        private static void Reset() { Reset(false); }

        private static void Reset(bool preserveNativeFade)
        {
            if (preserveNativeFade && tooltip == null) EnchantmentTooltipMerge.ReleaseHover();
            else EnchantmentTooltipMerge.Restore();
            if (tooltip != null) tooltip.Dispose();
            tooltip = null;
            shownText = shownDetails = itemName = fallbackText = null;
            hovered = null;
            hoveredId = 0UL;
        }

        private static void OnTick(WindowBase sender, UIEventArgs args)
        {
            int now = System.Environment.TickCount;
            // Keep the cheap idle probe throttled, but attach on the first UI tick
            // on which a known enchanted object's native tooltip becomes visible.
            if (hoveredId == 0UL && unchecked(now - nextCheck) < 0) return;
            nextCheck = unchecked(now + 100);
            try
            {
                EnchantmentTooltipMerge.Sweep();
                if (FairyEnchantments.Records.Count == 0) { Reset(); return; }
                if (unchecked(now - nextContext) >= 0)
                {
                    nextContext = unchecked(now + 1000);
                    EnchantmentRuntime.WatchContext();
                }
                if (UIManager.GetModalWindow() != null
                    || Sims3.UI.Hud.PieMenu.IsVisible) { Reset(); return; }
                Vector2 mouse = UIManager.GetCursorPosition();
                WindowBase hit = UIManager.GetWindowFromPoint(mouse);
                ulong id = HoveredId(hit);
                bool inventoryHover = IsInventoryHover(hit);
                if (id == 0UL && inventoryHover)
                {
                    InventoryItemWin cell = PickInventoryCell(hit, mouse);
                    if (cell != null) id = InventoryGuid(cell);
                }
                if (id == 0UL && inventoryHover)
                {
                    bool nativeVisible = EnchantmentTooltipMerge.NativePanelVisible(tooltip == null ? null : tooltip.TooltipWindow, mouse);
                    if (fallbackCell != hit || Math.Abs(mouse.x - fallbackMouse.x) > 3f || Math.Abs(mouse.y - fallbackMouse.y) > 3f || unchecked(now - nextInventoryFallback) >= 0 || (nativeVisible && !fallbackHadNativePanel))
                    {
                        fallbackCell = hit; fallbackMouse = mouse;
                        nextInventoryFallback = unchecked(now + 500);
                        fallbackId = InventoryByNativeTitle(mouse);
                    }
                    fallbackHadNativePanel = nativeVisible;
                    id = fallbackId;
                }
                else { fallbackCell = null; fallbackId = 0UL; fallbackHadNativePanel = false; }
                if (id == 0UL || !EnchantmentRuntime.IsEnchanted(id)) { Reset(true); return; }
                if (hoveredId != id)
                {
                    Reset(true);
                    hovered = GlobalFunctions.ConvertGuidToObject<GameObject>(new ObjectGuid(id));
                    if (hovered == null || hovered.HasBeenDestroyed || !EnchantmentRuntime.IsEnchanted(hovered)) { Reset(); return; }
                    hoveredId = id;
                    entered = now;
                    lastText = unchecked(now - 500);
                }
                if (hovered == null || hovered.HasBeenDestroyed || !EnchantmentRuntime.IsEnchanted(hovered)) { Reset(); return; }
                // Our own Grimoire supplies the complete native tooltip directly.
                if (hovered is Sims3.Gameplay.Objects.Arcana.GrandioseGrimoire && !hovered.InInventory) return;
                int elapsed = unchecked(now - entered);
                if (shownText == null || unchecked(now - lastText) >= 500)
                {
                    shownDetails = EnchantmentText.Describe(hovered);
                    if (String.IsNullOrEmpty(shownDetails)) { Reset(); return; }
                    itemName = hovered.GetLocalizedName();
                    shownText = JournalText.Format("Arcana.Enchant.Hover", itemName, shownDetails);
                    lastText = now;
                    EnchantmentTooltipMerge.Warm(shownDetails);
                }
                EnchantmentTooltipMerge.Prepare();
                if (EnchantmentTooltipMerge.TryAttach(itemName, shownDetails, tooltip == null ? null : tooltip.TooltipWindow, mouse)
                    || (!String.IsNullOrEmpty(hovered.CatalogName) && hovered.CatalogName != itemName
                        && EnchantmentTooltipMerge.TryAttach(hovered.CatalogName, shownDetails, tooltip == null ? null : tooltip.TooltipWindow, mouse)))
                {
                    if (tooltip != null) { tooltip.Dispose(); tooltip = null; }
                    return;
                }
                if (EnchantmentTooltipMerge.NativePanelVisible(tooltip == null ? null : tooltip.TooltipWindow, mouse))
                {
                    if (tooltip != null) { EnchantmentTooltipMerge.Restore(); tooltip.Dispose(); tooltip = null; }
                    return;
                }
                // Relic.CreateTooltip owns the rich culture/age/value panel. Never
                // race it with a standalone tooltip underneath; attach only to it.
                if (hovered is Sims3.Gameplay.Objects.Spawners.Relic) return;
                // The native merge has no independent hover timer. Only the standalone
                // fallback waits so it cannot appear before a native tooltip.
                if (elapsed > TooltipManager.TOOLTIP_DEFAULT_TIMEOUT_TIME * 1000f)
                {
                    if (tooltip != null) tooltip.TooltipWindow.Visible = false;
                    return;
                }
                if (elapsed < TooltipManager.TOOLTIP_DEFAULT_START_TIME * 1000f + 300f) return;
                if (tooltip == null || fallbackText != shownText)
                {
                    if (tooltip != null) { EnchantmentTooltipMerge.Restore(); tooltip.Dispose(); }
                    tooltip = new SimpleTextTooltip(itemName);
                    fallbackText = shownText;
                    IgnoreMouse(tooltip.TooltipWindow);
                }
                EnchantmentTooltipMerge.AttachFallback(tooltip.TooltipWindow as Text, shownDetails);
                Position(mouse);
            }
            catch (ResetException) { Reset(); throw; }
            catch (Exception error)
            {
                Reset();
                JournalBootstrap.ReportOnce("Showing enchanted object hover text", error);
            }
        }

        // Only the item actually under the pointer is inspected. No inventory/lot scans.
        private static ulong HoveredId(WindowBase window)
        {
            SceneMgrWindow scene = UIManager.GetSceneWindow();
            for (int depth = 0; window != null && depth < 16; depth++, window = window.Parent)
            {
                InventoryItemWin inventory = window as InventoryItemWin;
                if (inventory != null)
                {
                    return InventoryGuid(inventory);
                }
                if (window == scene)
                {
                    if (!scene.ForwardingEventsToGame || scene.MapViewModeEnabled || scene.IgnoreMouseFromCamera) return 0UL;
                    ScenePickArgs pick = scene.GetPreviousMouseMovePickArgs();
                    return pick.mObjectType == ScenePickObjectType.Object ? pick.mObjectId : 0UL;
                }
            }
            return 0UL;
        }

        private static bool IsInventoryHover(WindowBase window)
        {
            for (int depth = 0; window != null && depth < 16; depth++, window = window.Parent)
            {
                if (window is InventoryItemWin || window.GetType().Name.IndexOf("Inventory", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (window == UIManager.GetSceneWindow()) return false;
            }
            return false;
        }

        // Some HUD builds hit the containing grid rather than the transparent item icon.
        // Search only the hovered inventory branch and only windows covering the cursor.
        private static InventoryItemWin PickInventoryCell(WindowBase window, Vector2 mouse)
        {
            for (int depth = 0; window != null && depth < 12; depth++, window = window.Parent)
            {
                if (window == UIManager.GetSceneWindow()) break;
                if (window is InventoryItemWin) return (InventoryItemWin)window;
                if (window.GetType().Name.IndexOf("Inventory", StringComparison.OrdinalIgnoreCase) < 0) continue;
                int budget = 128;
                InventoryItemWin cell = PickInventoryChild(window, mouse, 0, ref budget);
                if (cell != null) return cell;
            }
            return null;
        }

        private static InventoryItemWin PickInventoryChild(WindowBase window, Vector2 mouse, int depth, ref int budget)
        {
            if (window == null || window.Disposed || !window.Visible || depth > 6 || --budget < 0) return null;
            Vector2 origin = window.WindowToScreen(new Vector2(0f, 0f));
            Rect area = window.Area;
            if (mouse.x < origin.x || mouse.y < origin.y || mouse.x > origin.x + area.Width || mouse.y > origin.y + area.Height) return null;
            InventoryItemWin cell = window as InventoryItemWin;
            if (cell != null) return cell;
            for (uint i = 0; i < 128 && budget > 0; i++)
            {
                WindowBase child = window.GetChildByIndex(i);
                if (child == null) break;
                cell = PickInventoryChild(child, mouse, depth + 1, ref budget);
                if (cell != null) return cell;
            }
            return null;
        }

        // Last resort for HUD variants with no exposed item ID. A title is usable only
        // if it identifies exactly one actual item in the selected Sim's inventory.
        // Never guess between identical objects or show another item's enchantment.
        private static ulong InventoryByNativeTitle(Vector2 mouse)
        {
            Sim actor = Sim.ActiveActor;
            if (actor == null || actor.Inventory == null || !EnchantmentTooltipMerge.NativePanelVisible(tooltip == null ? null : tooltip.TooltipWindow, mouse)) return 0UL;
            ulong found = 0UL;
            foreach (GameObject item in actor.Inventory.FindAll<GameObject>(false))
            {
                if (item == null || item.HasBeenDestroyed) continue;
                string name = item.GetLocalizedName();
                if (!EnchantmentTooltipMerge.HasVisibleName(name, tooltip == null ? null : tooltip.TooltipWindow, mouse)
                    && !EnchantmentTooltipMerge.HasVisibleName(item.CatalogName, tooltip == null ? null : tooltip.TooltipWindow, mouse)) continue;
                if (found != 0UL && found != item.ObjectId.Value) return 0UL;
                found = item.ObjectId.Value;
            }
            return found;
        }

        private static ulong InventoryGuid(InventoryItemWin window)
        {
            if (window.Tag is IInventoryItemStack || window.Tag is ObjectGuid || window.Tag is IGameObject) return ItemGuid(window.Tag, 0);
            ulong id = ItemGuid(window.Tag, 0);
            if (id != 0UL) return id;
            // InventoryItemWin is also used with an item/stack stored in a native member
            // instead of Tag. Inspect only known item-bearing members of this hovered cell.
            id = ReadItemMembers(window, 0);
            return id != 0UL ? id : ReadTypedItemMembers(window);
        }

        private static ulong ItemGuid(object value, int depth)
        {
            if (value == null || depth > 2) return 0UL;
            IInventoryItemStack stack = value as IInventoryItemStack;
            if (stack != null) return stack.Count > 0 ? stack.TopObject.Value : 0UL;
            if (value is ObjectGuid) return ((ObjectGuid)value).Value;
            IGameObject item = value as IGameObject;
            if (item != null) return item.ObjectId.Value;
            return ReadItemMembers(value, depth + 1);
        }

        private static readonly string[] ItemMembers = { "ItemStack", "InventoryItemStack", "Stack", "TopObject", "Item", "InventoryItem", "ObjectId", "ObjectGuid", "Object", "mItemStack", "mInventoryItemStack", "mStack", "mItem", "mInventoryItem", "mObjectId", "mObjectGuid", "mInventoryStack", "mInventoryItemStackData", "StackData", "mStackData", "TopObjectId", "mTopObject", "mObject", "ItemObject", "mItemObject" };
        private static ulong ReadItemMembers(object value, int depth)
        {
            if (value == null || depth > 2) return 0UL;
            Type type = value.GetType();
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            foreach (string name in ItemMembers)
            {
                try
                {
                    PropertyInfo property = type.GetProperty(name, flags);
                    object member = property != null && property.GetIndexParameters().Length == 0 ? property.GetValue(value, null) : null;
                    if (member == null)
                    {
                        FieldInfo field = type.GetField(name, flags);
                        if (field != null) member = field.GetValue(value);
                    }
                    if (member == null || Object.ReferenceEquals(member, value)) continue;
                    if (member is ulong && (name.IndexOf("ObjectId", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("ObjectGuid", StringComparison.OrdinalIgnoreCase) >= 0)) return (ulong)member;
                    ulong id = ItemGuid(member, depth + 1);
                    if (id != 0UL) return id;
                }
                catch (ResetException) { throw; }
                catch (TargetInvocationException error) { if (error.InnerException is ResetException) throw error.InnerException; }
                catch (Exception) { }
            }
            return 0UL;
        }

        // Unknown native field names are safe to inspect only when their declared
        // type actually represents an item/stack or object GUID, and only on this cell.
        private static ulong ReadTypedItemMembers(InventoryItemWin window)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            for (Type type = window.GetType(); type != null && type != typeof(WindowBase); type = type.BaseType)
            {
                foreach (FieldInfo field in type.GetFields(flags))
                {
                    if (!typeof(IInventoryItemStack).IsAssignableFrom(field.FieldType) && !typeof(IGameObject).IsAssignableFrom(field.FieldType)
                        && field.FieldType != typeof(ObjectGuid)) continue;
                    try { ulong id = ItemGuid(field.GetValue(window), 0); if (id != 0UL) return id; }
                    catch (ResetException) { throw; }
                    catch (Exception) { }
                }
            }
            return 0UL;
        }

        private static void Position(Vector2 mouse)
        {
            WindowBase window = tooltip.TooltipWindow;
            WindowBase parent = window.Parent;
            WindowBase main = UIManager.GetMainWindow();
            Vector2 position = parent.ScreenToWindow(mouse + new Vector2(18f, 22f));
            Vector2 lower = parent.ScreenToWindow(main.WindowToScreen(new Vector2(0f, 0f)));
            Vector2 upper = parent.ScreenToWindow(main.WindowToScreen(new Vector2(main.Area.Width, main.Area.Height)));
            Rect area = window.Area;
            position.x = Math.Max(lower.x, Math.Min(position.x, upper.x - area.Width));
            position.y = Math.Max(lower.y, Math.Min(position.y, upper.y - area.Height));
            window.Area = new Rect(position.x, position.y, position.x + area.Width, position.y + area.Height);
            window.Visible = true;
            window.MoveToFront();
        }

        private static void IgnoreMouse(WindowBase window)
        {
            if (window == null) return;
            window.IgnoreMouse = true;
            for (uint i = 0; i < 64; i++)
            {
                WindowBase child = window.GetChildByIndex(i);
                if (child == null) break;
                IgnoreMouse(child);
            }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;

    // Extend the native tooltip window, never replace its controller or object callback.
    // The fallback tooltip's native layer and control ID identify SimpleTextTooltip roots.
    internal static class EnchantmentTooltipMerge
    {
        private static WindowBase layer, attached;
        private static uint simpleId;
        private static Text simpleText, footer;
        private static Layout footerLayout;
        private static readonly List<Layout> extraLayouts = new List<Layout>();
        private static readonly List<Text> extraFooters = new List<Text>();
        private static string original, baseText, merged, details;
        private static Rect originalArea;
        private static float expectedHeight, expectedWidth;
        private static Color originalInk, maskedInk;
        private static bool titleMasked, retiring;
        private static readonly Dictionary<WindowBase, Rect> backgrounds = new Dictionary<WindowBase, Rect>();

        internal static void Start()
        {
            Stop();
            SimpleTextTooltip probe = new SimpleTextTooltip(String.Empty);
            try
            {
                layer = probe.TooltipWindow.Parent;
                simpleId = probe.TooltipWindow.ID;
            }
            finally { probe.Dispose(); }
        }

        internal static void Stop() { Restore(); layer = null; }

        // Do not tear down the footer on mouse exit while the native window is still fading.
        // Stop/exception paths still restore immediately. A reused native caption is never overwritten.
        internal static void ReleaseHover()
        {
            retiring = true;
            Sweep();
        }

        internal static void Sweep()
        {
            if (!retiring) return;
            if (attached == null || attached.Disposed || !attached.Visible
                || (simpleText != null && simpleText.Caption != merged)) Restore();
        }

        internal static void Restore()
        {
            if (attached != null && !attached.Disposed)
            {
                // A native controller can reuse the window for different text. Restore
                // only the text this attachment owns, never another object's new tooltip.
                Rect current = attached.Area;
                bool ownsCaption = simpleText == null || simpleText.Caption == merged;
                if (simpleText != null && ownsCaption) simpleText.Caption = original;
                RestoreInk();
                // Preserve native positioning and any geometry already replaced by its controller.
                if (ownsCaption && Math.Abs(current.Height - expectedHeight) < 1f && Math.Abs(current.Width - expectedWidth) < 1f)
                    attached.Area = new Rect(current.TopLeft.x, current.TopLeft.y,
                        current.TopLeft.x + originalArea.Width, current.TopLeft.y + originalArea.Height);
                if (simpleText == null)
                    foreach (KeyValuePair<WindowBase, Rect> part in backgrounds)
                    {
                        if (part.Key.Disposed || part.Key.Parent != attached) continue;
                        Rect a = part.Value, actual = part.Key.Area;
                        if (Math.Abs(actual.Width - (a.Width + expectedWidth - originalArea.Width)) < 1f
                            && Math.Abs(actual.Height - (a.Height + expectedHeight - originalArea.Height)) < 1f) part.Key.Area = a;
                    }
            }
            ClearExtraFooters();
            if (footerLayout != null) footerLayout.Dispose();
            footerLayout = null;
            backgrounds.Clear(); expectedHeight = expectedWidth = 0f;
            titleMasked = retiring = false;
            attached = null;
            simpleText = footer = null;
            original = baseText = merged = details = null;
        }

        internal static bool TryAttach(string name, string enchantments, WindowBase fallback, Vector2 mouse)
        {
            if (String.IsNullOrEmpty(name) || String.IsNullOrEmpty(enchantments) || layer == null || layer.Disposed) return false;
            Sweep();
            if (attached != null && attached != fallback)
            {
                if (attached.Disposed || !attached.Visible || (simpleText != null && simpleText.Caption != merged)) Restore();
                else if (!HasName(attached, name, 0, true))
                {
                    // A different object is under the pointer, but the previous native panel may still be fading.
                    ReleaseHover();
                }
                else if (simpleText == null && (footer == null || footer.Disposed || footer.Parent != attached)) Restore();
                else
                {
                    retiring = false;
                    if (details != enchantments || Math.Abs(attached.Area.Height - expectedHeight) > 1f
                        || Math.Abs(attached.Area.Width - expectedWidth) > 1f) Paint(enchantments);
                    return true;
                }
            }
            for (uint i = 0; i < 512; i++)
            {
                WindowBase candidate = layer.GetChildByIndex(i);
                if (candidate == null) break;
                if (candidate == fallback || !candidate.Visible || candidate.Disposed) continue;
                // Inventory tooltips can be native Text roots with a different layout ID.
                // Treat a matching root caption as text, never as a rich panel with a vertically centered title.
                Text rootText = candidate as Text;
                bool simple = rootText != null && (candidate.ID == simpleId || MatchesName(rootText.Caption, name) || MatchesRichTitle(rootText.Caption, name));
                Rect area = candidate.Area;
                // Restrict non-simple candidates to small, noninteractive tooltip panels.
                if (area.Width > 600f || area.Height > 600f || area.Width < 20f || area.Height < 15f) continue;
                if (!HasName(candidate, name, 0, true)) continue;
                Vector2 top = candidate.WindowToScreen(new Vector2(0f, 0f));
                if (Math.Abs(top.x - mouse.x) > 650f || Math.Abs(top.y - mouse.y) > 650f) continue;
                if (attached != null) Restore();
                attached = candidate;
                retiring = false;
                originalArea = candidate.Area;
                if (!simple) RememberBackgrounds(candidate, originalArea);
                simpleText = simple ? candidate as Text : null;
                original = simpleText == null ? null : simpleText.Caption;
                if (simpleText != null) originalInk = simpleText.TextColor;
                baseText = original;
                if (original != null && original.EndsWith("\n" + enchantments, StringComparison.Ordinal))
                    baseText = original.Substring(0, original.Length - enchantments.Length - 1);
                Paint(enchantments);
                return true;
            }
            return false;
        }

        // Bounded search within one tooltip panel; no object/inventory or whole-UI scan.
        private static bool HasName(WindowBase window, string name, int depth, bool rich)
        {
            if (depth > 5 || window == footer || extraFooters.Contains(window as Text)) return false;
            Text text = window as Text;
            if (text != null && (MatchesName(text.Caption, name) || (rich && MatchesRichTitle(text.Caption, name)))) return true;
            for (uint i = 0; i < 64; i++)
            {
                WindowBase child = window.GetChildByIndex(i);
                if (child == null) break;
                if (child.Visible && HasName(child, name, depth + 1, rich)) return true;
            }
            return false;
        }

        internal static bool MatchesName(string caption, string name)
        {
            if (String.IsNullOrEmpty(caption) || String.IsNullOrEmpty(name)) return false;
            caption = Normalize(caption);
            name = Normalize(name);
            if (!caption.StartsWith(name, StringComparison.CurrentCultureIgnoreCase)) return false;
            return caption.Length == name.Length || Char.IsWhiteSpace(caption[name.Length])
                || caption[name.Length] == '(' || caption[name.Length] == '[' || caption[name.Length] == ':';
        }

        // Relic tooltips add age/culture prefixes to the object name, e.g.
        // "Antique Egyptian Sigil of the Soulpeace Chambers". The title may wrap.
        private static bool MatchesRichTitle(string caption, string name)
        {
            if (String.IsNullOrEmpty(caption) || String.IsNullOrEmpty(name)) return false;
            caption = Normalize(caption); name = Normalize(name);
            int offset = caption.Length - name.Length;
            return offset > 0 && Char.IsWhiteSpace(caption[offset - 1])
                && caption.EndsWith(name, StringComparison.CurrentCultureIgnoreCase);
        }

        private static string Normalize(string value)
        {
            return String.Join(" ", value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        }

        internal static bool HasVisibleName(string name, WindowBase fallback, Vector2 mouse)
        {
            if (String.IsNullOrEmpty(name) || layer == null || layer.Disposed) return false;
            for (uint i = 0; i < 512; i++)
            {
                WindowBase candidate = layer.GetChildByIndex(i);
                if (candidate == null) break;
                if (candidate == fallback || candidate.Disposed || !candidate.Visible) continue;
                Rect area = candidate.Area;
                if (area.Width < 20f || area.Height < 15f || area.Width > 600f || area.Height > 600f) continue;
                Vector2 top = candidate.WindowToScreen(new Vector2(0f, 0f));
                if (Math.Abs(top.x - mouse.x) > 350f || Math.Abs(top.y - mouse.y) > 350f) continue;
                if (HasName(candidate, name, 0, !(candidate is Text && candidate.ID == simpleId))) return true;
            }
            return false;
        }

        private static void RememberBackgrounds(WindowBase panel, Rect bounds)
        {
            for (uint i = 0; i < 64; i++)
            {
                WindowBase child = panel.GetChildByIndex(i);
                if (child == null) break;
                if (child is Text || !child.Visible) continue;
                Rect area = child.Area;
                // Only the full-panel background; never stretch icons, headings or text.
                if (Math.Abs(area.TopLeft.x) < 4f && Math.Abs(area.TopLeft.y) < 4f
                    && Math.Abs(area.Width - bounds.Width) < 8f && Math.Abs(area.Height - bounds.Height) < 8f)
                    backgrounds[child] = area;
            }
        }

        // Do not create a second tooltip if a native rich panel is already visible nearby.
        internal static bool NativePanelVisible(WindowBase fallback, Vector2 mouse)
        {
            if (layer == null || layer.Disposed) return false;
            for (uint i = 0; i < 512; i++)
            {
                WindowBase candidate = layer.GetChildByIndex(i);
                if (candidate == null) break;
                if (candidate == fallback || candidate.Disposed || !candidate.Visible) continue;
                Rect area = candidate.Area;
                if (area.Width < 20f || area.Height < 15f || area.Width > 600f || area.Height > 600f) continue;
                Vector2 top = candidate.WindowToScreen(new Vector2(0f, 0f));
                if (mouse.x >= top.x - 100f && mouse.x <= top.x + area.Width + 100f
                    && mouse.y >= top.y - 100f && mouse.y <= top.y + area.Height + 100f) return true;
            }
            return false;
        }

        internal static string Append(string nativeText, string enchantments)
        {
            return JournalText.Format("Arcana.Enchant.Hover.Append", nativeText, enchantments);
        }

        // Load the footer during the native hover wait, not when the panel opens.
        // A detached hidden control is never a second tooltip.
        internal static void Prepare()
        {
            if (footer != null && !footer.Disposed) return;
            if (footerLayout != null) footerLayout.Dispose();
            footerLayout = UIManager.LoadLayoutAndAddToWindow(NativeLayouts.Key(NativeLayouts.EnchantmentTooltipFooter), UICategory.Tooltips);
            footer = NativeLayouts.Root<Text>(footerLayout, NativeLayouts.EnchantmentTooltipFooter);
            footer.DisposeOnDetach = false;
            footer.IgnoreMouse = true;
            footer.Visible = false;
            if (footer.Parent != null) footer.Parent.RemoveChild(footer);
        }

        // Allocate the colored runs during the native hover wait, so a rich
        // tooltip's first attachment does not load a layout for every line.
        internal static void Warm(string enchantments)
        {
            if (String.IsNullOrEmpty(enchantments)) return;
            Prepare();
            int runs = 1; // reserve the title run used by native Text roots
            bool normal = false;
            foreach (string line in enchantments.Split('\n'))
            {
                if (IsWarning(line)) { runs += 2; normal = false; }
                else if (!normal) { runs++; normal = true; }
            }
            FooterAt(Math.Min(runs, 24) - 1);
        }

        // Match only the two localized type lines; never color an unrelated name or duration.
        private static bool IsWarning(string line)
        {
            string suffix = " " + JournalText.Get("Arcana.Enchant.Status.InactiveSuffix");
            return line == JournalText.Format("Arcana.Enchant.Status.Type", JournalText.Get("Arcana.Journal.Grimoire.Type.Inventory")) + suffix
                || line == JournalText.Format("Arcana.Enchant.Status.Type", JournalText.Get("Arcana.Journal.Grimoire.Type.Household")) + suffix;
        }

        private static Text AttachLabel(int index, string caption, uint color)
        {
            Text label = FooterAt(index);
            if (label.Parent != attached)
            {
                if (label.Parent != null) label.Parent.RemoveChild(label);
                attached.AddChild(label);
            }
            label.Caption = caption;
            label.TextColor = new Color(color);
            label.Visible = true;
            return label;
        }

        private static float Measure(Text label, float width)
        {
            label.Area = new Rect(0f, 0f, width, 20f);
            label.AutoSize(false);
            return label.Area.Width;
        }

        private static void ClearExtraFooters()
        {
            foreach (Layout layout in extraLayouts) layout.Dispose();
            extraLayouts.Clear();
            extraFooters.Clear();
        }

        private static Text FooterAt(int index)
        {
            if (index == 0) return footer;
            while (extraFooters.Count < index)
            {
                Layout layout = UIManager.LoadLayoutAndAddToWindow(NativeLayouts.Key(NativeLayouts.EnchantmentTooltipFooter), UICategory.Tooltips);
                Text label = NativeLayouts.Root<Text>(layout, NativeLayouts.EnchantmentTooltipFooter);
                extraLayouts.Add(layout);
                extraFooters.Add(label);
                label.DisposeOnDetach = false;
                label.IgnoreMouse = true;
                label.Visible = false;
                if (label.Parent != null) label.Parent.RemoveChild(label);
            }
            return extraFooters[index - 1];
        }

        // Standalone fallback uses the same colored footer, but never masquerades as
        // a native match: TryAttach will still look for a newly visible native panel.
        internal static void AttachFallback(Text window, string enchantments)
        {
            if (window == null || window.Disposed) return;
            if (attached == window && details == enchantments && window.Caption == merged) return;
            Restore();
            attached = simpleText = window;
            originalArea = window.Area;
            original = baseText = window.Caption;
            originalInk = window.TextColor;
            Paint(enchantments);
        }

        private static void RestoreInk()
        {
            if (titleMasked && simpleText != null && !simpleText.Disposed && simpleText.TextColor.ARGB == maskedInk.ARGB)
                simpleText.TextColor = originalInk;
            titleMasked = false;
        }

        private static float Height(Text label, float left, float top, float width)
        {
            label.Area = new Rect(left, top, left + width, top + 20f);
            label.AutoSize(true);
            float height = Math.Max(18f, label.Area.Height);
            label.Area = new Rect(left, top, left + width, top + height);
            return height;
        }

        private static float TextWidth(Text label)
        {
            float width = 0f;
            string caption = label.Caption;
            foreach (string line in caption.Split('\n'))
            {
                label.Caption = line;
                width = Math.Max(width, Measure(label, 1000f));
            }
            label.Caption = caption;
            return (float)Math.Ceiling(width) + 4f; // rounding and glyph overhang
        }

        private static void Paint(string enchantments)
        {
            details = enchantments;
            bool warning = false;
            foreach (string line in enchantments.Split('\n')) if (IsWarning(line)) warning = true;
            Rect current = attached.Area;
            if (simpleText != null && !warning)
            {
                RestoreInk();
                ClearExtraFooters();
                if (footer != null) footer.Visible = false;
                merged = Append(baseText, enchantments);
                simpleText.Caption = merged;
                simpleText.Area = new Rect(current.TopLeft.x, current.TopLeft.y,
                    current.TopLeft.x + Math.Max(240f, originalArea.Width), current.TopLeft.y + originalArea.Height);
                simpleText.AutoSize(true);
                expectedHeight = simpleText.Area.Height;
                expectedWidth = simpleText.Area.Width;
            }
            else
            {
                Prepare();
                const float padding = 10f, gap = 4f;
                float panelWidth = originalArea.Width;
                int used = 0;
                Text title = null;
                if (simpleText != null)
                {
                    // Expanding a Text root moves its vertically aligned native caption into the footer.
                    // Keep the native caption for identity/reuse checks, mask only its ink, and render
                    // the original title at the top with the same owned children as the colored runs.
                    merged = baseText;
                    simpleText.Caption = merged;
                    if (!titleMasked) originalInk = simpleText.TextColor;
                    maskedInk = new Color(originalInk.ARGB & 0x00FFFFFFu);
                    simpleText.TextColor = maskedInk;
                    titleMasked = true;
                    title = AttachLabel(used++, baseText, originalInk.ARGB);
                    panelWidth = Math.Max(panelWidth, TextWidth(title) + padding * 2f);
                }
                List<Text> normals = new List<Text>();
                List<Text> reds = new List<Text>();
                List<float> widths = new List<float>();
                List<float> redWidths = new List<float>();
                string[] lines = enchantments.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    Text red = null;
                    float redWidth = 0f;
                    if (IsWarning(line))
                    {
                        string suffix = JournalText.Get("Arcana.Enchant.Status.InactiveSuffix");
                        string prefix = line.Substring(0, line.Length - suffix.Length).TrimEnd();
                        Text normal = AttachLabel(used++, prefix, EnchantmentText.Navy);
                        red = AttachLabel(used++, suffix, EnchantmentText.Red);
                        normals.Add(normal);
                        widths.Add(TextWidth(normal));
                        redWidth = TextWidth(red);
                    }
                    else
                    {
                        while (i + 1 < lines.Length && !IsWarning(lines[i + 1])) line += "\n" + lines[++i];
                        Text normal = AttachLabel(used++, line, EnchantmentText.Navy);
                        normals.Add(normal);
                        widths.Add(TextWidth(normal));
                    }
                    reds.Add(red); redWidths.Add(redWidth);
                    float needed = widths[widths.Count - 1] + (red == null ? 0f : gap + redWidth) + padding * 2f;
                    panelWidth = Math.Max(panelWidth, needed);
                }
                // Measure first, then lay out every run using the final width. In long translations
                // the suffix wraps as a whole rather than being clipped against the right edge.
                panelWidth = Math.Max(originalArea.Width, Math.Min(panelWidth, 520f));
                float available = panelWidth - padding * 2f;
                // Give native autosizing the measured final width before arranging child controls.
                attached.Area = new Rect(current.TopLeft.x, current.TopLeft.y, current.TopLeft.x + panelWidth,
                    current.TopLeft.y + Math.Max(current.Height, originalArea.Height));
                float top = originalArea.Height + 4f;
                if (title != null) top = padding + Height(title, padding, padding, available) + gap;
                for (int i = 0; i < normals.Count; i++)
                {
                    Text normal = normals[i], red = reds[i];
                    bool sameLine = red != null && widths[i] + gap + redWidths[i] <= available;
                    float normalHeight = Height(normal, padding, top, sameLine ? widths[i] : available);
                    if (red == null) { top += normalHeight; continue; }
                    float redX = sameLine ? padding + widths[i] + gap : padding;
                    float redY = sameLine ? top : top + normalHeight;
                    float redHeight = Height(red, redX, redY, sameLine ? redWidths[i] : available);
                    top = Math.Max(top + normalHeight, redY + redHeight);
                }
                for (int i = Math.Max(0, used - 1); i < extraFooters.Count; i++) extraFooters[i].Visible = false;
                expectedHeight = top + padding;
                expectedWidth = panelWidth;
                attached.Area = new Rect(current.TopLeft.x, current.TopLeft.y, current.TopLeft.x + panelWidth, current.TopLeft.y + expectedHeight);
                foreach (KeyValuePair<WindowBase, Rect> part in backgrounds)
                {
                    if (part.Key.Disposed || part.Key.Parent != attached) continue;
                    Rect a = part.Value;
                    part.Key.Area = new Rect(a.TopLeft.x, a.TopLeft.y, a.BottomRight.x + panelWidth - originalArea.Width, a.BottomRight.y + expectedHeight - originalArea.Height);
                }
            }
            KeepOnScreen(attached);
        }

        private static void KeepOnScreen(WindowBase window)
        {
            WindowBase parent = window.Parent;
            WindowBase main = UIManager.GetMainWindow();
            Vector2 low = parent.ScreenToWindow(main.WindowToScreen(new Vector2(0f, 0f)));
            Vector2 high = parent.ScreenToWindow(main.WindowToScreen(new Vector2(main.Area.Width, main.Area.Height)));
            Rect area = window.Area;
            float x = Math.Max(low.x, Math.Min(area.TopLeft.x, high.x - area.Width));
            float y = Math.Max(low.y, Math.Min(area.TopLeft.y, high.y - area.Height));
            window.Area = new Rect(x, y, x + area.Width, y + area.Height);
        }
    }
}
