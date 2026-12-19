using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using BarRaider.SdTools;
using Newtonsoft.Json;
using p4ktest.SC;
using SCJMapper_V2.SC;

namespace starcitizen.Plus
{
    /// <summary>
    /// Creates keyboard bindings for Star Citizen actions that have none.
    ///
    /// The generated combos use two modifiers that are rarely held together
    /// (e.g. Right Ctrl + Right Shift + Numpad 1), so they are practically impossible
    /// to trigger by accident, but trivial for the Stream Deck to send.
    ///
    /// Bindings are written to USER\Client\0\Profiles\default\actionmaps.xml.
    /// Star Citizen keeps that file in memory and rewrites it on exit, so while the
    /// game is running the binding is queued and written right after the game closes.
    /// </summary>
    public static class BindingGenerator
    {
        public class GeneratedBinding
        {
            public string Function { get; set; }   // "<actionmap>-<action>"
            public string Keyboard { get; set; }   // e.g. "rctrl+rshift+np_1"
            public bool Pending { get; set; }      // not yet written to actionmaps.xml
            public bool Custom { get; set; }       // chosen by the user instead of generated
            public DateTime Created { get; set; }

            // replacing a key set in the game (or the game's default key)
            public bool Overwrite { get; set; }
            public string ReplacedKey { get; set; } // the key it replaced, e.g. "f7" (for display and pending undo)

            // exact keyboard <rebind> input before the plugin wrote, so Remove can put it back:
            // null = there was no keyboard line, "kb1_ " = key removed in the game, "kb1_lalt+k" = key set in the game
            public bool PreviousKnown { get; set; }
            public string PreviousInput { get; set; }
        }

        public class Result
        {
            public bool Ok { get; set; }
            public string Keyboard { get; set; }
            public bool Pending { get; set; }
            public string Message { get; set; }
        }

        // Modifier pairs, safest first. Right Alt is avoided: on many layouts (DE, FR, ...)
        // it is AltGr and Windows injects an extra Left Ctrl.
        private static readonly string[] ModifierPairs =
        {
            "rctrl+rshift",
            "lalt+rctrl",
            "lalt+rshift",
            "lctrl+rshift",
        };

        private static readonly string[] BaseKeys =
        {
            "np_1", "np_2", "np_3", "np_4", "np_5", "np_6", "np_7", "np_8", "np_9", "np_0",
            "np_add", "np_subtract", "np_multiply", "np_divide", "np_period",
            "f1", "f2", "f3", "f4", "f5", "f6", "f7", "f8", "f9", "f10", "f11", "f12",
            "insert", "home", "pgup", "delete", "end", "pgdn",
            "1", "2", "3", "4", "5", "6", "7", "8", "9", "0",
        };

        private static readonly HashSet<string> Modifiers =
            new HashSet<string> { "lalt", "ralt", "lshift", "rshift", "lctrl", "rctrl" };

        private static readonly object Sync = new object();
        private static List<GeneratedBinding> _generated;
        private static Thread _waiter;

        /// <summary>Test hooks (--test-bind): use another actionmaps.xml / data folder.</summary>
        public static string ActionMapsOverride { get; set; }
        public static string DataDirOverride
        {
            get => _dataDirOverride;
            set { lock (Sync) { _dataDirOverride = value; _generated = null; } }
        }
        private static string _dataDirOverride;

        public static string DataDir
        {
            get
            {
                var dir = DataDirOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StarCitizenPlus");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        private static string StoreFile => Path.Combine(DataDir, TheUser.UsePTU ? "generated_bindings_ptu.json" : "generated_bindings.json");

        public static string ActionMapsFile => ActionMapsOverride ?? Path.Combine(SCPath.SCClientProfilePath, "actionmaps.xml");

        /// <summary>Test hook (--test-bind): the test edits a copy, so the running game doesn't matter.</summary>
        public static bool IgnoreGameRunning { get; set; }

        public static bool IsGameRunning()
        {
            if (IgnoreGameRunning) return false;
            try
            {
                return Process.GetProcessesByName("StarCitizen").Length > 0;
            }
            catch
            {
                return false;
            }
        }

        public static List<GeneratedBinding> GeneratedBindings()
        {
            lock (Sync)
            {
                Load();
                return _generated.ToList();
            }
        }

        /// <summary>Normalises "RShift+rctrl+NP_1" to "rctrl+rshift+np_1" for comparisons.</summary>
        public static string Normalize(string keyboard)
        {
            if (string.IsNullOrWhiteSpace(keyboard)) return null;
            var parts = keyboard.ToLowerInvariant().Split('+').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            var mods = parts.Where(Modifiers.Contains).OrderBy(p => p, StringComparer.Ordinal);
            var keys = parts.Where(p => !Modifiers.Contains(p));
            return string.Join("+", mods.Concat(keys));
        }

        /// <summary>Picks the first safe combo that no action uses yet.</summary>
        public static string SuggestCombo(DProfileReader reader)
        {
            var used = new HashSet<string>(
                reader.AllActions().Select(a => Normalize(a.Keyboard)).Where(k => k != null));

            lock (Sync)
            {
                Load();
                foreach (var g in _generated) used.Add(Normalize(g.Keyboard));
            }

            // keys that are already bound on their own: avoid them as base keys first,
            // so a missing modifier can never fire a different action.
            var plainUsed = new HashSet<string>(used.Where(k => !k.Contains("+")));

            var excluded = ExcludedKeys();
            var candidates =
                from key in BaseKeys
                from mods in ModifierPairs
                let combo = mods + "+" + key
                where !used.Contains(Normalize(combo)) && !IsExcluded(excluded, mods, key)
                orderby plainUsed.Contains(key) ? 1 : 0, Array.IndexOf(ModifierPairs, mods), Array.IndexOf(BaseKeys, key)
                select combo;

            return candidates.FirstOrDefault();
        }

        /// <param name="overwrite">also replace a key set in the game (Remove brings it back)</param>
        public static Result Generate(DProfileReader reader, string function, bool overwrite = false)
        {
            var action = reader.FindAction(function);
            if (action == null)
                return new Result { Message = "Unknown action " + function };

            bool ownKey;
            lock (Sync)
            {
                Load();
                ownKey = _generated.Any(g => g.Function == function);
            }

            if (!string.IsNullOrWhiteSpace(action.Keyboard) && !overwrite && !ownKey)
                return new Result { Message = "Already bound to " + action.Keyboard, Keyboard = action.Keyboard, Ok = true };

            var combo = SuggestCombo(reader);
            if (combo == null)
                return new Result { Message = ExcludedKeys().Count > 0
                    ? "No free safe key combination left - allow more keys under Appearance > Safe keys"
                    : "No free safe key combination left" };

            return Assign(reader, function, combo, false, overwrite);
        }

        /// <summary>
        /// Gives the action its key from the game's defaultProfile.xml again by deleting its keyboard line
        /// in actionmaps.xml (whoever set it: the game, the user or this plugin).
        /// </summary>
        public static Result ResetToDefault(DProfileReader reader, string function)
        {
            var action = reader.FindAction(function);
            if (action == null)
                return new Result { Message = "Unknown action " + function };
            if (IsGameRunning())
                return new Result { Message = "Close Star Citizen first, then reset the key" };

            var error = EditActionMaps(doc => RemoveKeyboardLines(doc, function));
            if (error != null) return new Result { Message = error };

            lock (Sync)
            {
                Load();
                _generated.RemoveAll(g => g.Function == function);
                Save();
            }

            var key = string.IsNullOrWhiteSpace(action.DefaultKeyboard) ? null : action.DefaultKeyboard;
            reader.ApplyKeyboardBinding(function, key);
            return new Result
            {
                Ok = true,
                Keyboard = key,
                Message = key != null ? "Reset to the Star Citizen default key." : "Reset - this action has no default key in Star Citizen.",
            };
        }

        /// <summary>
        /// Binds a key combination the user picked, e.g. "rctrl+rshift+k".
        /// Works for actions without a keyboard key and for keys this plugin set before
        /// (never overwrites a binding the user made in the game).
        /// </summary>
        public static Result SetCustom(DProfileReader reader, string function, string keyboard, bool overwrite = false)
        {
            var combo = Normalize(keyboard);
            var error = Validate(combo);
            if (error != null) return new Result { Message = error };

            var action = reader.FindAction(function);
            if (action == null)
                return new Result { Message = "Unknown action " + function };

            return Assign(reader, function, combo, true, overwrite);
        }

        private static readonly System.Text.RegularExpressions.Regex KeyName =
            new System.Text.RegularExpressions.Regex("^[a-z0-9_]+$");

        private static string Validate(string combo)
        {
            if (string.IsNullOrEmpty(combo)) return "No key given";
            var parts = combo.Split('+');
            var keys = parts.Where(p => !Modifiers.Contains(p)).ToList();
            if (keys.Count != 1) return "Press exactly one key, optionally with modifiers (Ctrl, Shift, Alt)";
            if (parts.Length - 1 > 3) return "Too many modifiers";
            if (!parts.All(p => KeyName.IsMatch(p))) return "Unsupported key " + combo;
            if (keys[0] == "escape") return "Escape can't be bound";
            if (parts.Contains("ralt")) return "Right Alt (AltGr) can't be used - use Left Alt instead";
            return null;
        }

        private static Result Assign(DProfileReader reader, string function, string combo, bool custom, bool overwrite = false)
        {
            var action = reader.FindAction(function);

            GeneratedBinding existing;
            lock (Sync)
            {
                Load();
                existing = _generated.FirstOrDefault(g => g.Function == function);
            }

            if (existing == null && !string.IsNullOrWhiteSpace(action.Keyboard) && !overwrite)
                return new Result
                {
                    Keyboard = action.Keyboard,
                    Message = "This action already has a key (" + action.Keyboard + ") set in Star Citizen. Use Change key to replace it."
                };

            // the key set in the game that this replaces (kept across later changes, so Remove brings it back)
            var replacesGameKey = existing != null ? existing.Overwrite : !string.IsNullOrWhiteSpace(action.Keyboard);
            var replacedKey = existing != null ? existing.ReplacedKey : (replacesGameKey ? action.Keyboard : null);

            if (existing != null && Normalize(existing.Keyboard) == combo)
                return new Result { Ok = true, Keyboard = combo, Pending = existing.Pending, Message = "That key is already set" };

            // replace a key the plugin set before
            if (existing != null)
            {
                if (!existing.Pending)
                {
                    if (IsGameRunning())
                        return new Result { Message = "Close Star Citizen first, then change the key" };
                    var removeError = EditActionMaps(doc => RemoveRebind(doc, existing, action.DefaultKeyboard));
                    if (removeError != null) return new Result { Message = removeError };
                }
                lock (Sync)
                {
                    _generated.RemoveAll(g => g.Function == function);
                    Save();
                }
                reader.ApplyKeyboardBinding(function, null);
            }

            var entry = new GeneratedBinding
            {
                Function = function, Keyboard = combo, Created = DateTime.Now, Pending = true, Custom = custom,
                Overwrite = replacesGameKey, ReplacedKey = replacedKey,
            };
            lock (Sync)
            {
                Load();
                _generated.Add(entry);
                Save();
            }

            reader.ApplyKeyboardBinding(function, combo);

            if (IsGameRunning())
            {
                StartWaitingForGameExit();
                return new Result
                {
                    Ok = true, Keyboard = combo, Pending = true,
                    Message = "Star Citizen is running: the key will be saved automatically when you close the game. It works after the next game start."
                };
            }

            var error = FlushPending();
            return error == null
                ? new Result { Ok = true, Keyboard = combo, Message = "Saved to actionmaps.xml (backup created)." }
                : new Result { Ok = false, Keyboard = combo, Pending = true, Message = error };
        }

        /// <summary>Removes a binding this plugin generated.</summary>
        public static Result Remove(DProfileReader reader, string function)
        {
            GeneratedBinding entry;
            lock (Sync)
            {
                Load();
                entry = _generated.FirstOrDefault(g => g.Function == function);
            }
            if (entry == null) return new Result { Message = "This binding was not generated by the plugin" };

            var defaultKey = reader.FindAction(function)?.DefaultKeyboard;
            string restored;
            if (!entry.Pending)
            {
                if (IsGameRunning())
                    return new Result { Message = "Close Star Citizen first, then remove the binding" };

                var error = EditActionMaps(doc => RemoveRebind(doc, entry, defaultKey));
                if (error != null) return new Result { Message = error };
                restored = RestoredKey(entry, defaultKey);
            }
            else
            {
                restored = entry.ReplacedKey; // never written: the file still has the original
            }

            lock (Sync)
            {
                _generated.RemoveAll(g => g.Function == function);
                Save();
            }
            reader.ApplyKeyboardBinding(function, restored);
            return new Result
            {
                Ok = true,
                Keyboard = restored,
                Message = restored != null ? "Removed - the original key is back." : "Binding removed",
            };
        }

        /// <summary>After a reload from disk, re-apply bindings that are still waiting for the game to close.</summary>
        public static void ReapplyPending(DProfileReader reader)
        {
            foreach (var g in GeneratedBindings().Where(g => g.Pending))
            {
                var a = reader.FindAction(g.Function);
                if (a != null && (string.IsNullOrWhiteSpace(a.Keyboard) || g.Overwrite))
                    reader.ApplyKeyboardBinding(g.Function, g.Keyboard);
            }
            if (GeneratedBindings().Any(g => g.Pending)) StartWaitingForGameExit();
        }

        /// <summary>Writes queued bindings into actionmaps.xml. Returns an error text or null.</summary>
        public static string FlushPending()
        {
            List<GeneratedBinding> pending;
            lock (Sync)
            {
                Load();
                pending = _generated.Where(g => g.Pending).ToList();
            }
            if (pending.Count == 0) return null;

            var error = EditActionMaps(doc =>
            {
                foreach (var p in pending) AddRebind(doc, p);
            });

            if (error == null)
            {
                lock (Sync)
                {
                    foreach (var p in pending) p.Pending = false;
                    Save();
                }
                Logger.Instance.LogMessage(TracingLevel.INFO, $"BindingGenerator: wrote {pending.Count} binding(s) to {ActionMapsFile}");
            }
            return error;
        }

        private static void StartWaitingForGameExit()
        {
            lock (Sync)
            {
                if (_waiter != null && _waiter.IsAlive) return;
                _waiter = new Thread(() =>
                {
                    while (IsGameRunning()) Thread.Sleep(5000);
                    Thread.Sleep(5000); // let the game finish writing actionmaps.xml on exit
                    var error = FlushPending();
                    if (error != null) Logger.Instance.LogMessage(TracingLevel.ERROR, "BindingGenerator: " + error);
                }) { IsBackground = true, Name = "SC exit watcher" };
                _waiter.Start();
            }
        }

        // ---------------------------------------------------------------- actionmaps.xml

        private static string EditActionMaps(Action<XDocument> edit)
        {
            try
            {
                var file = ActionMapsFile;
                XDocument doc;

                if (File.Exists(file))
                {
                    var backup = file + ".scplus-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bak";
                    File.Copy(file, backup, true);
                    PruneBackups(file);
                    doc = XDocument.Load(file);
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    doc = new XDocument(new XElement("ActionMaps",
                        new XElement("ActionProfiles",
                            new XAttribute("version", "1"), new XAttribute("optionsVersion", "2"),
                            new XAttribute("rebindVersion", "2"), new XAttribute("profileName", "default"))));
                }

                edit(doc);

                // write it the way the game does: no xml declaration, no BOM, 1 space indent
                var tmp = file + ".tmp";
                var ws = new XmlWriterSettings { OmitXmlDeclaration = true, Indent = true, IndentChars = " ", Encoding = new UTF8Encoding(false) };
                var sb = new StringBuilder();
                using (var w = XmlWriter.Create(sb, ws)) doc.Save(w);
                File.WriteAllText(tmp, sb.ToString().Replace("\" />", "\"/>") + "\n", new UTF8Encoding(false)); // game style: <x a="1"/>
                File.Copy(tmp, file, true);
                File.Delete(tmp);
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return "No write access to " + ActionMapsFile;
            }
            catch (Exception ex)
            {
                Logger.Instance.LogMessage(TracingLevel.ERROR, $"EditActionMaps {ex}");
                return "Could not update actionmaps.xml: " + ex.Message;
            }
        }

        private static void PruneBackups(string file)
        {
            try
            {
                var dir = Path.GetDirectoryName(file);
                var old = Directory.GetFiles(dir, Path.GetFileName(file) + ".scplus-*.bak")
                    .OrderByDescending(f => f).Skip(10);
                foreach (var f in old) File.Delete(f);
            }
            catch { /* best effort */ }
        }

        private static XElement DefaultProfile(XDocument doc)
        {
            var root = doc.Root;
            var profile = root.Elements("ActionProfiles").FirstOrDefault(p => (string)p.Attribute("profileName") == "default");
            if (profile == null)
            {
                profile = new XElement("ActionProfiles",
                    new XAttribute("version", "1"), new XAttribute("optionsVersion", "2"),
                    new XAttribute("rebindVersion", "2"), new XAttribute("profileName", "default"));
                root.Add(profile);
            }
            return profile;
        }

        private static void Split(string function, out string map, out string action)
        {
            var dash = function.IndexOf('-');
            map = function.Substring(0, dash);
            action = function.Substring(dash + 1);
        }

        internal static void AddRebind(XDocument doc, GeneratedBinding entry)
        {
            var keyboard = entry.Keyboard;
            Split(entry.Function, out var mapName, out var actionName);
            var profile = DefaultProfile(doc);

            var map = profile.Elements("actionmap").FirstOrDefault(m => (string)m.Attribute("name") == mapName);
            if (map == null)
            {
                map = new XElement("actionmap", new XAttribute("name", mapName));
                profile.Add(map);
            }

            var action = map.Elements("action").FirstOrDefault(a => (string)a.Attribute("name") == actionName);
            if (action == null)
            {
                action = new XElement("action", new XAttribute("name", actionName));
                map.Add(action);
            }

            var kb = action.Elements("rebind").FirstOrDefault(r => ((string)r.Attribute("input") ?? "").StartsWith("kb"));

            if (!entry.PreviousKnown)
            {
                entry.PreviousInput = (string)kb?.Attribute("input");
                entry.PreviousKnown = true;
            }

            if (kb != null)
            {
                var existing = ((string)kb.Attribute("input")).Substring(((string)kb.Attribute("input")).IndexOf('_') + 1).Trim();
                if (existing.Length > 0 && !entry.Overwrite)
                {
                    // the user bound it in the game meanwhile: never overwrite without being asked
                    Logger.Instance.LogMessage(TracingLevel.WARN, $"BindingGenerator: {entry.Function} got a key in the game ({existing}) - not overwritten");
                    return;
                }
                kb.SetAttributeValue("input", "kb1_" + keyboard);
            }
            else
            {
                action.Add(new XElement("rebind", new XAttribute("input", "kb1_" + keyboard)));
            }
        }

        /// <summary>
        /// Takes out a key this plugin wrote. If the action has a default key in the game, the line becomes
        /// "kb1_ " (= no key) again: deleting it would bring the default key back (e.g. F7 for shields increase).
        /// </summary>
        internal static void RemoveRebind(XDocument doc, GeneratedBinding entry, string defaultKeyboard)
        {
            var keyboard = entry.Keyboard;
            Split(entry.Function, out var mapName, out var actionName);
            var action = DefaultProfile(doc).Elements("actionmap")
                .Where(m => (string)m.Attribute("name") == mapName)
                .Elements("action").FirstOrDefault(a => (string)a.Attribute("name") == actionName);
            if (action == null) return;

            foreach (var r in action.Elements("rebind")
                         .Where(r => Normalize(((string)r.Attribute("input") ?? "").Replace("kb1_", "")) == Normalize(keyboard))
                         .ToList())
            {
                if (entry.PreviousKnown)
                {
                    // put back exactly what was there before
                    if (entry.PreviousInput == null) r.Remove();
                    else r.SetAttributeValue("input", entry.PreviousInput);
                }
                else if (!string.IsNullOrWhiteSpace(defaultKeyboard))
                    r.SetAttributeValue("input", "kb1_ "); // bindings made before 2.0.6: the line was "no key"
                else
                    r.Remove();
            }
            if (!action.HasElements) action.Remove();
        }

        internal static void RemoveKeyboardLines(XDocument doc, string function)
        {
            Split(function, out var mapName, out var actionName);
            var action = DefaultProfile(doc).Elements("actionmap")
                .Where(m => (string)m.Attribute("name") == mapName)
                .Elements("action").FirstOrDefault(a => (string)a.Attribute("name") == actionName);
            if (action == null) return;
            foreach (var r in action.Elements("rebind").Where(r => ((string)r.Attribute("input") ?? "").StartsWith("kb")).ToList())
                r.Remove();
            if (!action.HasElements) action.Remove();
        }

        /// <summary>The key the action has again after <see cref="RemoveRebind"/>, or null.</summary>
        private static string RestoredKey(GeneratedBinding entry, string defaultKeyboard)
        {
            if (!entry.PreviousKnown) return null;
            if (entry.PreviousInput == null) return string.IsNullOrWhiteSpace(defaultKeyboard) ? null : defaultKeyboard;
            var key = entry.PreviousInput.Substring(entry.PreviousInput.IndexOf('_') + 1).Trim();
            return key.Length > 0 ? key : null;
        }

        // ---------------------------------------------------------------- excluded keys

        /// <summary>Base key groups the user can switch off as a whole ("@numpad" etc. in the excluded list).</summary>
        public static readonly Dictionary<string, string[]> KeyGroups = new Dictionary<string, string[]>
        {
            ["@numpad"] = BaseKeys.Where(k => k.StartsWith("np_")).ToArray(),
            ["@fkeys"] = BaseKeys.Where(k => System.Text.RegularExpressions.Regex.IsMatch(k, @"^f\d+$")).ToArray(),
            ["@nav"] = new[] { "insert", "home", "pgup", "delete", "end", "pgdn" },
            ["@digits"] = BaseKeys.Where(k => k.Length == 1 && char.IsDigit(k[0])).ToArray(),
        };

        private static string ExcludedFile => Path.Combine(DataDir, "excluded_keys.json");
        private static List<string> _excluded;

        /// <summary>
        /// What generated bindings must not use: a key ("np_5"), a modifier ("rctrl": no pair with it),
        /// a whole combo ("rctrl+rshift+np_5") or a group ("@numpad"). Set in the panel, shared by all buttons.
        /// </summary>
        public static List<string> ExcludedKeys()
        {
            lock (Sync)
            {
                if (_excluded == null)
                {
                    try
                    {
                        _excluded = File.Exists(ExcludedFile)
                            ? JsonConvert.DeserializeObject<List<string>>(File.ReadAllText(ExcludedFile)) ?? new List<string>()
                            : new List<string>();
                    }
                    catch { _excluded = new List<string>(); }
                }
                return _excluded.ToList();
            }
        }

        public static List<string> SetExcludedKeys(IEnumerable<string> keys)
        {
            var clean = (keys ?? Enumerable.Empty<string>())
                .Select(k => (k ?? "").Trim().ToLowerInvariant())
                .Where(k => k.Length > 0)
                .Select(k => k.StartsWith("@") ? k : Normalize(k))
                .Where(k => k != null && (!k.StartsWith("@") || KeyGroups.ContainsKey(k)))
                .Distinct().ToList();
            lock (Sync)
            {
                _excluded = clean;
                try { File.WriteAllText(ExcludedFile, JsonConvert.SerializeObject(clean, Newtonsoft.Json.Formatting.Indented)); }
                catch (Exception ex) { Logger.Instance.LogMessage(TracingLevel.ERROR, $"excluded keys save {ex}"); }
            }
            return clean.ToList();
        }

        private static bool IsExcluded(List<string> excluded, string mods, string key)
        {
            if (excluded.Count == 0) return false;
            var combo = Normalize(mods + "+" + key);
            var modList = mods.Split('+');
            foreach (var x in excluded)
            {
                if (x == combo || x == key) return true;
                if (Modifiers.Contains(x) && modList.Contains(x)) return true;
                if (KeyGroups.TryGetValue(x, out var group) && group.Contains(key)) return true;
                // a combo of modifiers only ("rctrl+rshift"): don't use that pair
                if (x.Contains("+") && x.Split('+').All(Modifiers.Contains) && x == Normalize(mods)) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- persistence

        private static void Load()
        {
            if (_generated != null) return;
            try
            {
                _generated = File.Exists(StoreFile)
                    ? JsonConvert.DeserializeObject<List<GeneratedBinding>>(File.ReadAllText(StoreFile)) ?? new List<GeneratedBinding>()
                    : new List<GeneratedBinding>();
            }
            catch
            {
                _generated = new List<GeneratedBinding>();
            }
        }

        private static void Save()
        {
            try
            {
                File.WriteAllText(StoreFile, JsonConvert.SerializeObject(_generated, Newtonsoft.Json.Formatting.Indented));
            }
            catch (Exception ex)
            {
                Logger.Instance.LogMessage(TracingLevel.ERROR, $"BindingGenerator save {ex}");
            }
        }
    }
}
