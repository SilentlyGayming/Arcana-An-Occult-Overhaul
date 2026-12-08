using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace SupernaturalExpanded.Journal
{
    internal static class FairyMenuRules
    {
        private static readonly string[] TrickKeys = {
            "hothead", "chatteringteeth", "tummytwister", "goldandtoads", "skivvies", "innerbeauty"
        };

        internal static bool IsFairyAction(string typeName, string actionKey)
        {
            // Match native types and untranslated social keys, never the localized caption.
            if (string.IsNullOrEmpty(typeName) || !typeName.StartsWith("Sims3.Gameplay.", StringComparison.Ordinal)) return false;
            if (typeName.IndexOf("Fairy", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (typeName == "Sims3.Gameplay.Actors.Sim+ICanFly+Definition") return true;
            string key = Normalize(actionKey);
            if (key.IndexOf("fairy", StringComparison.Ordinal) >= 0) return true;
            foreach (string trick in TrickKeys) if (key == trick) return true;
            return false;
        }

        private static string Normalize(string value)
        {
            StringBuilder result = new StringBuilder();
            if (value != null) foreach (char c in value) if (char.IsLetterOrDigit(c)) result.Append(char.ToLowerInvariant(c));
            return result.ToString();
        }

        internal static string[] Path(string[] native, string root, bool grouped, bool social)
        {
            // Fairy tricks belong directly under Fairy, rather than Fairy > Friendly/Mean.
            return Path(grouped && social ? null : native, root, grouped);
        }

        internal static string[] Path(string[] native, string root, bool grouped)
        {
            if (!grouped) return native;
            if (native != null && native.Length > 0 && native[0] == root) return (string[])native.Clone();
            List<string> path = new List<string>();
            path.Add(root);
            if (native != null) foreach (string part in native) if (!string.IsNullOrEmpty(part)) path.Add(part);
            return path.ToArray();
        }
    }

    internal static class FairyMenu
    {
        private const BindingFlags InstanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private static readonly Dictionary<Type, MemberInfo> actionMembers = new Dictionary<Type, MemberInfo>();

        internal static string ActionKey(InteractionDefinition native)
        {
            Type type = native.GetType();
            MemberInfo member;
            if (!actionMembers.TryGetValue(type, out member))
            {
                for (Type current = type; current != null && member == null; current = current.BaseType)
                {
                    foreach (string name in new[] { "ActionKey", "mActionKey" })
                    {
                        FieldInfo field = current.GetField(name, InstanceMembers);
                        if (field != null && field.FieldType == typeof(string)) { member = field; break; }
                        PropertyInfo property = current.GetProperty(name, InstanceMembers);
                        if (property != null && property.PropertyType == typeof(string) && property.GetIndexParameters().Length == 0)
                        { member = property; break; }
                    }
                }
                actionMembers[type] = member;
            }
            FieldInfo stored = member as FieldInfo;
            if (stored != null) return stored.GetValue(native) as string;
            PropertyInfo accessor = member as PropertyInfo;
            return accessor == null ? null : accessor.GetValue(native, null) as string;
        }

        private static bool Candidate(InteractionDefinition native)
        {
            if (native == null || native is FairyMenuDefinition) return false;
            string name = native.GetType().FullName;
            if (name == null || !name.StartsWith("Sims3.Gameplay.", StringComparison.Ordinal)) return false;
            if (FairyMenuRules.IsFairyAction(name, null)) return true;
            return name.IndexOf(".Socializing.", StringComparison.Ordinal) >= 0
                && FairyMenuRules.IsFairyAction(name, ActionKey(native));
        }

        internal static InteractionDefinition Wrap(InteractionDefinition native)
        {
            if (!Candidate(native)) return native;
            bool grouped = FairyMenuRules.IsFairyAction(native.GetType().FullName, ActionKey(native));
            bool solo = native is ISoloInteractionDefinition;
            bool fire = native is IUsableDuringFire;
            if (solo && fire) return new SoloFireFairyMenuDefinition(native, grouped);
            if (solo) return new SoloFairyMenuDefinition(native, grouped);
            if (fire) return new FireFairyMenuDefinition(native, grouped);
            return new FairyMenuDefinition(native, grouped);
        }

        internal static void Install(Sim target)
        {
            if (target == null || target.HasBeenDestroyed) return;
            Replace(target.Interactions, true);
            Replace(target.SoloInteractions, true);
        }

        // Fairy traps live on ordinary objects; they are gated in place without moving them into a Fairy menu.
        internal static void InstallObject(GameObject target)
        {
            if (target == null || target.HasBeenDestroyed || target is Sim) return;
            Replace(target.Interactions, false);
        }

        private static void Replace(List<InteractionObjectPair> pairs, bool sim)
        {
            if (pairs == null) return;
            for (int i = 0; i < pairs.Count; i++)
            {
                InteractionObjectPair pair = pairs[i];
                if (pair == null || !Candidate(pair.InteractionDefinition)) continue;
                InteractionDefinition native = pair.InteractionDefinition;
                bool bound = FairyNativeBindings.For(FairyNativeBindings.Key(native, ActionKey(native))) != null;
                if (!sim && !bound) continue;
                InteractionDefinition wrapped = sim ? Wrap(native) : WrapUngrouped(native);
                pairs[i] = new FairyMenuPair(wrapped, pair.Target, bound ? FairyTuning.Open(pair.Tuning) : pair.Tuning);
            }
        }

        internal static InteractionDefinition WrapUngrouped(InteractionDefinition native)
        {
            bool solo = native is ISoloInteractionDefinition;
            bool fire = native is IUsableDuringFire;
            if (solo && fire) return new SoloFireFairyMenuDefinition(native, false);
            if (solo) return new SoloFairyMenuDefinition(native, false);
            if (fire) return new FireFairyMenuDefinition(native, false);
            return new FairyMenuDefinition(native, false);
        }

        internal static void Clear() { actionMembers.Clear(); }
    }

    internal sealed class FairyMenuPair : InteractionObjectPair
    {
        internal FairyMenuPair(InteractionDefinition definition, IGameObject target, InteractionTuning tuning)
            : base(definition, target, tuning) { }
    }

    // Groups native Fairy actions and binds the catalogued ones to Arcana's rules. Native routing, pickers, animations and target checks are retained.
    [Persistable]
    internal class FairyMenuDefinition : InteractionDefinition, IHasTraitIcon, IHasMenuPathIcon, IOverridesVisualType
    {
        internal InteractionDefinition Native;
        internal bool Grouped;
        internal FairyMenuDefinition(InteractionDefinition native, bool grouped) { Native = native; Grouped = grouped; }

        public InteractionVisualTypes GetVisualType
        {
            get { IOverridesVisualType provider = Native as IOverridesVisualType; return provider == null ? InteractionVisualTypes.Standard : provider.GetVisualType; }
        }
        public ResourceKey GetTraitIcon(Sim sim, GameObject target)
        { return OccultActionIcons.For(sim); }
        public ResourceKey GetPathIcon(Sim sim, GameObject target)
        { return OccultActionIcons.For(sim); }
        public string[] GetPath(bool female)
        {
            string type = Native.GetType().FullName;
            bool social = type != null && type.IndexOf(".Socializing.", StringComparison.Ordinal) >= 0;
            return FairyMenuRules.Path(Native.GetPath(female), JournalText.Get("Arcana.Fairy.Menu"), Grouped, social);
        }
        public string GetInteractionName(IActor actor, IGameObject target, InteractionObjectPair pair)
        { return Native.GetInteractionName(actor, target, new InteractionObjectPair(Native, target)); }
        public string GetInteractionName(ref InteractionInstanceParameters parameters)
        { InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native); return Native.GetInteractionName(ref original); }
        internal string BindingKey { get { return FairyNativeBindings.Key(Native, FairyMenu.ActionKey(Native)); } }
        internal FairyAbility Ability { get { return FairyNativeBindings.For(BindingKey); } }

        private bool Governs(IActor actor)
        {
            return MagicLifecycle.CastingInstalled && FairyPower.IsFairy(actor as Sim)
                && (Ability != null || FairyNativeBindings.IsAuraStop(BindingKey));
        }

        // Arcana's committed rank, perk, cooldown, suppression and price come first; the native test then keeps its target and safety checks.
        public InteractionTestResult Test(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tooltip)
        {
            Sim actor = parameters.Actor as Sim;
            FairyAbility ability = Governs(actor) ? Ability : null;
            if (ability != null)
            {
                string reason;
                if (!FairyAbilityRules.Allows(actor, ability, parameters.Target as GameObject, out reason))
                {
                    if (reason != null) tooltip = InteractionInstance.CreateTooltipCallback(reason);
                    return InteractionTestResult.Def_TestFailed;
                }
                FairyPower.PinNative(actor);
            }
            InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native);
            using(new NativePerkTestScope(actor!=null && MagicCasters.ReadRules(actor).AllPerks,Native.GetType()))
                return Native.Test(ref original, ref tooltip);
        }
        public void AddInteractions(InteractionObjectPair pair, IActor actor, List<InteractionObjectPair> results)
        {
            List<InteractionObjectPair> expanded = new List<InteractionObjectPair>();
            Native.AddInteractions(new InteractionObjectPair(Native, pair.Target), actor, expanded);
            foreach (InteractionObjectPair item in expanded)
            {
                bool bound = FairyNativeBindings.For(FairyNativeBindings.Key(item.InteractionDefinition, FairyMenu.ActionKey(item.InteractionDefinition))) != null;
                InteractionDefinition wrapped = item.Target is Sim ? FairyMenu.Wrap(item.InteractionDefinition)
                    : bound ? FairyMenu.WrapUngrouped(item.InteractionDefinition) : item.InteractionDefinition;
                results.Add(new FairyMenuPair(wrapped, item.Target, bound ? FairyTuning.Open(item.Tuning) : item.Tuning));
            }
        }
        public InteractionInstance CreateInstanceFromParameters(ref InteractionInstanceParameters parameters)
        {
            InteractionDefinition implementation = Governs(parameters.Actor) ? (InteractionDefinition)new FairyAbilityCast.Definition(Native) : Native;
            InteractionInstanceParameters original = parameters.CloneForNewInteraction(implementation);
            original.SetInteractionObjectPair(new FairyMenuPair(implementation, parameters.Target, new InteractionObjectPair(Native, parameters.Target).Tuning));
            return implementation.CreateInstanceFromParameters(ref original);
        }
        public InteractionInstance CreateInstance(IGameObject target, IActor actor, InteractionPriority priority, bool autonomous, bool cancellable)
        {
            if (!Governs(actor)) return Native.CreateInstance(target, actor, priority, autonomous, cancellable);
            InteractionInstanceParameters parameters = new InteractionInstanceParameters(new InteractionObjectPair(Native, target), actor, priority, autonomous, cancellable);
            return CreateInstanceFromParameters(ref parameters);
        }
        public InteractionInstance CreateInstanceWithCallbacks(IGameObject target, IActor actor, InteractionPriority priority, bool autonomous,
            bool cancellable, Callback started, Callback completed, Callback failed)
        {
            if (!Governs(actor)) return Native.CreateInstanceWithCallbacks(target, actor, priority, autonomous, cancellable, started, completed, failed);
            FairyAbilityCast.Definition cast = new FairyAbilityCast.Definition(Native);
            InteractionObjectPair.sTuningCache[new Pair<Type, Type>(cast.GetType(), target.GetType())] = new InteractionObjectPair(Native, target).Tuning;
            return cast.CreateInstanceWithCallbacks(target, actor, priority, autonomous, cancellable, started, completed, failed);
        }
        public void PopulatePieMenuPicker(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> tabs,
            out List<ObjectPicker.HeaderInfo> headers, out int selectable)
        { InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native); Native.PopulatePieMenuPicker(ref original, out tabs, out headers, out selectable); }
        public MenuItem.ObjectPickerTitleDelegate GetPickerTitleDelegate() { return Native.GetPickerTitleDelegate(); }
    }

    [Persistable]
    internal sealed class SoloFairyMenuDefinition : FairyMenuDefinition, ISoloInteractionDefinition
    { internal SoloFairyMenuDefinition(InteractionDefinition native, bool grouped) : base(native, grouped) { } }
    [Persistable]
    internal sealed class FireFairyMenuDefinition : FairyMenuDefinition, IUsableDuringFire
    { internal FireFairyMenuDefinition(InteractionDefinition native, bool grouped) : base(native, grouped) { } }
    [Persistable]
    internal sealed class SoloFireFairyMenuDefinition : FairyMenuDefinition, ISoloInteractionDefinition, IUsableDuringFire
    { internal SoloFireFairyMenuDefinition(InteractionDefinition native, bool grouped) : base(native, grouped) { } }
}
