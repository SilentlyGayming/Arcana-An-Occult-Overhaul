namespace Arcana
{
    using global::System;
    using global::System.Reflection;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Objects.Environment;
    using global::Sims3.Gameplay.Seasons;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;

    internal static class ArcanaCheats
    {
        internal const string UnlockCommand = "unlockallspells";
        internal const string EnchantmentUnlockCommand = "UnlockAllEnchantments";
        internal const string PerkUnlockCommand = "UnlockAllPerks";
        internal const string PerkRemoveCommand = "RemoveAllPerks";
        internal const string PowerResetCommand = "ResetMagicPower";
        internal const string FreeEnchantingCommand = "FreeEnchanting";
        [Persistable(false)] private static bool freeEnchanting;
        internal static bool FreeEnchanting { get { return freeEnchanting; } }

        private sealed class Cheat
        {
            internal readonly string Name, HelpKey;
            internal readonly CommandHandler Handler;
            internal bool Registered;
            internal Cheat(string name, string helpKey, CommandHandler handler) { Name = name; HelpKey = helpKey; Handler = handler; }
        }

        private static readonly Cheat[] Cheats =
        {
            new Cheat(UnlockCommand, "Arcana.Cheat.UnlockAll.Help",
                new CommandHandler(new SpellUnlockCommand(UnlockSpells, delegate { Usage("Arcana.Cheat.UnlockAll.Help"); }).Execute)),
            new Cheat(EnchantmentUnlockCommand, "Arcana.Cheat.UnlockEnchantments.Help",
                new CommandHandler(new SpellUnlockCommand(UnlockEnchantments, delegate { Usage("Arcana.Cheat.UnlockEnchantments.Help"); }).Execute)),
            new Cheat(PerkUnlockCommand, "Arcana.Cheat.UnlockPerks.Help",
                new CommandHandler(new SpellUnlockCommand(UnlockPerks, delegate { Usage("Arcana.Cheat.UnlockPerks.Help"); }).Execute)),
            new Cheat(PerkRemoveCommand, "Arcana.Cheat.RemovePerks.Help",
                new CommandHandler(new SpellUnlockCommand(RemovePerks, delegate { Usage("Arcana.Cheat.RemovePerks.Help"); }).Execute)),
            new Cheat(PowerResetCommand, "Arcana.Cheat.ResetPower.Help",
                new CommandHandler(new SpellUnlockCommand(ResetPower, delegate { Usage("Arcana.Cheat.ResetPower.Help"); }).Execute)),
            new Cheat(FreeEnchantingCommand, "Arcana.Cheat.FreeEnchanting.Help", new CommandHandler(SetFreeEnchanting))
        };
        [Persistable(false)] private static bool active;

        internal static void Start()
        {
            active = true;
            VerifyRegistration();
            // The console can be rebuilt after world load; check once more when the game settles.
            try { JournalBootstrap.RunLater(VerifyRegistration); }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Scheduling the cheat registration check", error); }
        }

        private static void VerifyRegistration()
        {
            if (!active) return;
            foreach (Cheat cheat in Cheats)
            {
                try
                {
                    if (!Register(cheat.Name, JournalText.Get(cheat.HelpKey), cheat.Handler, ref cheat.Registered))
                        throw new InvalidOperationException("The native console cannot register " + cheat.Name);
                }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Registering the " + cheat.Name + " cheat", error); }
            }
            try { WeatherStoneCheat.Register(); }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Registering the Weather Stone cheat", error); }
            // Arcana - Developer Diagnostics replaces the earlier Quick Study and enchantment developer packages.
            InvokeOptionalDeveloper("ArcanaDiagnostics", "RegisterFromArcana");
            InvokeOptionalDeveloper("ArcanaVisitorsDev", "RegisterFromArcana");
        }

        private static void InvokeOptionalDeveloper(string assemblyName, string methodName)
        {
            try
            {
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (!string.Equals(assembly.GetName().Name, assemblyName, StringComparison.Ordinal)) continue;
                    Type bootstrap = assembly.GetType(assemblyName + ".Bootstrap", false);
                    MethodInfo method = bootstrap == null ? null : bootstrap.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static);
                    if (method == null) throw new MissingMethodException(assemblyName + ".Bootstrap", methodName);
                    object result = method.Invoke(null, null);
                    if (methodName == "RegisterFromArcana" && result is bool && !(bool)result)
                        throw new InvalidOperationException("The optional developer commands were not registered.");
                    break;
                }
            }
            catch (TargetInvocationException error)
            {
                ResetException reset = error.InnerException as ResetException;
                if (reset != null) throw reset;
                JournalBootstrap.ReportOnce(assemblyName + " developer command: " + methodName, error);
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce(assemblyName + " developer command: " + methodName, error); }
        }

        internal static bool Register(string name, string help, CommandHandler handler, ref bool registered)
        {
            if (!CommandSystem.Exists()) return true;
            if (registered && !string.IsNullOrEmpty(CommandSystem.GetCommandHelp(name))) return true;
            registered = CommandSystem.RegisterCommand(name, help, handler);
            return registered && !string.IsNullOrEmpty(CommandSystem.GetCommandHelp(name));
        }

        internal static void Stop()
        {
            active = false;
            freeEnchanting = false;
            try
            {
                WeatherStoneCheat.Stop();
                InvokeOptionalDeveloper("ArcanaDiagnostics", "StopFromArcana");
                InvokeOptionalDeveloper("ArcanaVisitorsDev", "StopFromArcana");
            }
            finally
            {
                foreach (Cheat cheat in Cheats)
                {
                    if (cheat.Registered && CommandSystem.Exists()) CommandSystem.UnregisterCommand(cheat.Name);
                    cheat.Registered = false;
                }
            }
        }

        private static void Usage(string key)
        {
            SimpleMessageDialog.Show(JournalText.Get("Arcana.Journal.Title"), JournalText.Get(key));
        }

        private static int SetFreeEnchanting(object[] arguments)
        {
            if (arguments == null || arguments.Length == 0) freeEnchanting = !freeEnchanting;
            else if (arguments.Length == 1 && String.Equals(arguments[0] as string, "on", StringComparison.OrdinalIgnoreCase)) freeEnchanting = true;
            else if (arguments.Length == 1 && String.Equals(arguments[0] as string, "off", StringComparison.OrdinalIgnoreCase)) freeEnchanting = false;
            else
            {
                Usage("Arcana.Cheat.FreeEnchanting.Help");
                return -1;
            }
            JournalBootstrap.TryRun("Refreshing free enchanting costs", JournalBootstrap.RefreshGrimoireCosts);
            return 1;
        }

        private delegate int Unlock(Sim selected);

        private static int Run(string action, string selectKey, string successKey, Predicate<Sim> eligible, Unlock unlock)
        {
            try
            {
                Sim selected = Sim.ActiveActor;
                if (selected == null || selected.HasBeenDestroyed || !eligible(selected))
                {
                    Usage(selectKey);
                    return -1;
                }
                int count = unlock(selected);
                if (count < 0) { SpellKnowledge.Notify(selected, "Arcana.Cheat.CannotSave"); return -1; }
                SpellKnowledge.Notify(selected, successKey, selected.FullName, count);
                JournalBootstrap.RefreshMeter();
                JournalBootstrap.RefreshPerkPoints();
                return 1;
            }
            catch (ResetException) { throw; }
            catch (Exception error)
            {
                JournalBootstrap.Report(action, error);
                Usage("Arcana.Cheat.CannotSave");
                return -1;
            }
        }

        private static int UnlockSpells()
        {
            return Run("Unlocking all ordinary spells", "Arcana.Cheat.SelectWitch", "Arcana.Cheat.UnlockAll.Success",
                MagicCasters.IsCaster, SpellKnowledge.UnlockAllOrdinary);
        }

        private static int UnlockEnchantments()
        {
            return Run("Unlocking all enchantment recipes", "Arcana.Cheat.UnlockEnchantments.SelectFairy",
                "Arcana.Cheat.UnlockEnchantments.Success", EnchantmentKnowledge.IsFairy, EnchantmentKnowledge.UnlockAll);
        }

        private static int UnlockPerks()
        {
            return Run("Unlocking all perks", "Arcana.Cheat.UnlockPerks.SelectCaster", "Arcana.Cheat.UnlockPerks.Success",
                MagicCasters.IsCaster, GrantPerks);
        }

        private static OccultTree ActiveTree(Sim selected)
        {
            CasterKind kind;
            if (!MagicCasters.TryKind(selected, out kind)) return null;
            return (kind == CasterKind.Genie ? PerkProgressSource.Genie
                : kind == CasterKind.Fairy ? PerkProgressSource.Fairy : PerkProgressSource.Witch).Tree;
        }

        private static int GrantPerks(Sim selected)
        {
            OccultTree tree = ActiveTree(selected);
            if (tree == null) return -1;
            int count = tree.Ledger.GrantAll(selected.SimDescription.SimDescriptionId, tree);
            if (count >= 0 && FairyPower.IsFairy(selected)) FairyNeeds.Refresh(selected);
            return count;
        }

        private static int RemovePerks()
        {
            return Run("Removing selected occult perks", "Arcana.Cheat.UnlockPerks.SelectCaster", "Arcana.Cheat.RemovePerks.Success",
                MagicCasters.IsCaster, ClearPerks);
        }

        private static int ClearPerks(Sim selected)
        {
            OccultTree tree = ActiveTree(selected);
            if (tree == null) return -1;
            int removed = tree.Ledger.RemoveAll(selected.SimDescription.SimDescriptionId, tree);
            if (removed >= 0)
            {
                MagicCasters.UpdateHands(selected);
                if (FairyPower.IsFairy(selected))
                {
                    CastingRules rules = MagicCasters.ReadRules(selected);
                    FairyNeeds.Refresh(selected);
                    FairyMoodlets.UpdateDepletion(selected, rules, FairyPower.Get(selected, rules));
                }
            }
            return removed;
        }

        private static int ResetPower()
        {
            return Run("Refilling selected occult Magical Power", "Arcana.Cheat.UnlockPerks.SelectCaster", "Arcana.Cheat.ResetPower.Success",
                MagicCasters.IsCaster, RefillPower);
        }

        private static int RefillPower(Sim selected)
        {
            CastingRules rules = MagicCasters.ReadRules(selected);
            if (rules.Caster == CasterKind.Fairy)
            {
                SpellKnowledgeSkill state = FairyPower.Read(selected.SimDescription, true);
                if (state == null) return -1;
                state.FairyPower = rules.Capacity;
                FairyPower.PinNative(selected);
                FairyMoodlets.UpdateDepletion(selected, rules, state.FairyPower);
            }
            else if (rules.Caster == CasterKind.Genie)
            {
                GenieMagicSkill state = GeniePower.Read(selected.SimDescription, true);
                if (state == null) return -1;
                state.Power = rules.Capacity;
            }
            else
            {
                if (selected.Motives == null || selected.Motives.GetMotive(CommodityKind.MagicFatigue) == null) return -1;
                // Native MagicFatigue runs in the opposite direction to Arcana's power.
                selected.Motives.ChangeValue(CommodityKind.MagicFatigue,
                    selected.Motives.GetMin(CommodityKind.MagicFatigue) - selected.Motives.GetValue(CommodityKind.MagicFatigue));
            }
            return 0;
        }
    }

    internal sealed class SpellUnlockCommand
    {
        internal delegate int UnlockSelectedSpells();
        internal delegate void ShowSpellUnlockUsage();

        private readonly UnlockSelectedSpells unlock;
        private readonly ShowSpellUnlockUsage usage;

        internal SpellUnlockCommand(UnlockSelectedSpells unlock, ShowSpellUnlockUsage usage)
        {
            this.unlock = unlock;
            this.usage = usage;
        }

        internal int Execute(object[] arguments)
        {
            if (arguments != null && arguments.Length != 0)
            {
                usage();
                return -1;
            }
            return unlock();
        }
    }

    internal static class WeatherStoneCheat
    {
        internal const string Name = "ActivateWeatherStone";
        internal const string Alias = "ActiveWeatherStone";
        private static readonly CommandHandler Handler = new CommandHandler(Execute);
        [Persistable(false)] private static bool registered, aliasRegistered;
        [Persistable(false)] private static int generation;

        internal static void Register()
        {
            if (!CommandSystem.Exists()) return;
            RegisterOne(Name, ref registered);
            RegisterOne(Alias, ref aliasRegistered);
        }

        private static void RegisterOne(string name, ref bool ready)
        {
            if (ready && !string.IsNullOrEmpty(CommandSystem.GetCommandHelp(name))) return;
            ready = CommandSystem.RegisterCommand(name, JournalText.Get("Arcana.Cheat.Weather.Help"), Handler);
            if (!ready || string.IsNullOrEmpty(CommandSystem.GetCommandHelp(name)))
                throw new InvalidOperationException("The console could not register " + name);
        }

        internal static int Execute(object[] arguments)
        {
            Sim selected = Sim.ActiveActor;
            WeatherStone.SummonWeatherType kind;
            string weather;
            if (!StoneAccess.TryWeather(selected, out kind, out weather)) return 1;
            if (!GameStates.IsLiveState)
            {
                Say("Arcana.Cheat.Weather.LiveMode");
                return -1;
            }
            if (arguments != null && arguments.Length != 0)
            {
                if (arguments.Length == 1 && string.Equals(arguments[0] as string, "status", StringComparison.OrdinalIgnoreCase))
                {
                    ShowStatus();
                    return 1;
                }
                Say("Arcana.Cheat.Weather.Usage", Name);
                return -1;
            }
            int requestedGeneration = generation;
            try
            {
                JournalBootstrap.RunLater(delegate
                {
                    if (requestedGeneration == generation && GameStates.IsLiveState) Activate(selected);
                });
                Say("Arcana.Cheat.Weather.Queued");
                return 1;
            }
            catch (ResetException) { throw; }
            catch (Exception error)
            {
                JournalBootstrap.Report("Queueing Weather Stone activation", error);
                Say("Arcana.Cheat.Weather.Failed");
                return -1;
            }
        }

        private static void Activate(Sim selected)
        {
            try
            {
                string weather, reason;
                if (!StoneAccess.ActivateSelectedWeather(WeatherStone.Instance, selected, out weather, out reason))
                {
                    if (!string.IsNullOrEmpty(reason)) Say(reason, JournalText.Get(weather), Name);
                    return;
                }
                Say("Arcana.Cheat.Weather.Summoned", JournalText.Get(weather));
            }
            catch (ResetException) { throw; }
            catch (Exception error)
            {
                JournalBootstrap.Report("Activating the selected supernatural's Weather Stone effect", error);
                Say("Arcana.Cheat.Weather.Failed");
            }
        }

        private static void ShowStatus()
        {
            WeatherStone stone = WeatherStone.Instance;
            if (!SeasonsManager.Enabled) { Say("Arcana.Cheat.Weather.Reason.NoSeasons"); return; }
            if (stone == null || stone.HasBeenDestroyed) { Say("Arcana.Cheat.Weather.Reason.NoStone"); return; }
            string fortune = GenieRain.sRain == null ? string.Empty
                : JournalText.Get(GenieRain.Active ? "Arcana.Cheat.Weather.Status.FortuneActive" : "Arcana.Cheat.Weather.Status.FortunePending");
            Say("Arcana.Cheat.Weather.Status", SeasonsManager.CurrentWeather, stone.CurrentWeatherStoneState, fortune);
        }

        private static void Say(string key, params object[] args)
        {
            StyledNotification.Show(new StyledNotification.Format(JournalText.Format(key, args),
                StyledNotification.NotificationStyle.kGameMessagePositive));
        }

        internal static void Stop()
        {
            generation++;
            try { if (registered && CommandSystem.Exists()) CommandSystem.UnregisterCommand(Name); }
            finally
            {
                registered = false;
                try { if (aliasRegistered && CommandSystem.Exists()) CommandSystem.UnregisterCommand(Alias); }
                finally { aliasRegistered = false; }
            }
        }
    }
}
