using System;
using System.IO;
using System.Linq;
using BarRaider.SdTools;
using BarRaider.SdTools.Events;
using BarRaider.SdTools.Wrappers;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using starcitizen.Plus;

// ReSharper disable StringLiteralTypo

namespace starcitizen.Buttons
{

    [PluginActionId("com.scplus.starcitizen.static")]
    public class Static : StarCitizenKeypadBase
    {
        protected class PluginSettings
        {
            public static PluginSettings CreateDefaultSettings()
            {
                return new PluginSettings
                {
                    Function = string.Empty,
                    Icon = string.Empty,
                    IconColor = string.Empty, // empty = global default (set by the PI) or white
                };
            }

            [JsonProperty(PropertyName = "function")]
            public string Function { get; set; }

            /// <summary>File name inside the Icons folder, empty = don't touch the key image.</summary>
            [JsonProperty(PropertyName = "icon")]
            public string Icon { get; set; }

            [JsonProperty(PropertyName = "iconColor")]
            public string IconColor { get; set; }

            /// <summary>Show the action name as the key title.</summary>
            [JsonProperty(PropertyName = "autoTitle")]
            public bool AutoTitle { get; set; }

            [FilenameProperty]
            [JsonProperty(PropertyName = "clickSound")]
            public string ClickSoundFilename { get; set; }
        }


        PluginSettings settings;
        private CachedSound _clickSound = null;
        private string _shownImage;
        private string _shownTitle;


        public Static(SDConnection connection, InitialPayload payload) : base(connection, payload)
        {
            if (payload.Settings == null || payload.Settings.Count == 0)
            {
                settings = PluginSettings.CreateDefaultSettings();
                Connection.SetSettingsAsync(JObject.FromObject(settings)).Wait();
            }
            else
            {
                settings = payload.Settings.ToObject<PluginSettings>();
                HandleFileNames();
            }

            Connection.OnSendToPlugin += Connection_OnSendToPlugin;
            UpdateKey();
        }


        public override void KeyPressed(KeyPayload payload)
        {
            if (Program.dpReader == null)
            {
                StreamDeckCommon.ForceStop = true;
                return;
            }

            StreamDeckCommon.ForceStop = false;

            var action = Program.dpReader.GetBinding(settings.Function);
            if (action != null)
            {
                Logger.Instance.LogMessage(TracingLevel.INFO, CommandTools.ConvertKeyString(action.Keyboard));

                StreamDeckCommon.SendKeypressDown(CommandTools.ConvertKeyString(action.Keyboard));
            }
            else if (!string.IsNullOrEmpty(settings.Function))
            {
                // no keyboard binding: tell the user instead of silently doing nothing
                Connection.ShowAlert();
            }

            if (_clickSound != null)
            {
                try
                {
                    AudioPlaybackEngine.Instance.PlaySound(_clickSound);
                }
                catch (Exception ex)
                {
                    Logger.Instance.LogMessage(TracingLevel.FATAL, $"PlaySound: {ex}");
                }
            }
        }

        public override void KeyReleased(KeyPayload payload)
        {
            if (Program.dpReader == null)
            {
                StreamDeckCommon.ForceStop = true;
                return;
            }

            StreamDeckCommon.ForceStop = false;

            var action = Program.dpReader.GetBinding(settings.Function);
            if (action != null)
            {
                Logger.Instance.LogMessage(TracingLevel.INFO, CommandTools.ConvertKeyString(action.Keyboard));

                StreamDeckCommon.SendKeypressUp(CommandTools.ConvertKeyString(action.Keyboard));
            }
        }

        public override void Dispose()
        {
            Connection.OnSendToPlugin -= Connection_OnSendToPlugin;
            base.Dispose();
        }


        public override void ReceivedSettings(ReceivedSettingsPayload payload)
        {
            BarRaider.SdTools.Tools.AutoPopulateSettings(settings, payload.Settings);
            HandleFileNames();
            UpdateKey();
        }

        /// <summary>Applies icon + title from the settings to the physical key.</summary>
        private void UpdateKey()
        {
            try
            {
                var image = IconRenderer.Render(settings.Icon, settings.IconColor);
                if (image != _shownImage)
                {
                    if (image != null)
                        Connection.SetImageAsync(image).Wait();
                    else if (_shownImage != null)
                        Connection.SetDefaultImageAsync().Wait(); // icon was removed: back to the user's/default image
                    _shownImage = image;
                }

                string title = null;
                if (settings.AutoTitle)
                {
                    title = Program.dpReader?.FindAction(settings.Function)?.UILabel ?? "";
                }
                if (title != _shownTitle)
                {
                    Connection.SetTitleAsync(title).Wait(); // null = back to the user's title
                    _shownTitle = title;
                }
            }
            catch (Exception ex)
            {
                Logger.Instance.LogMessage(TracingLevel.ERROR, $"UpdateKey: {ex}");
            }
        }

        private void Connection_OnSendToPlugin(object sender, SDEventReceivedEventArgs<SendToPlugin> e)
        {
            try
            {
                var payload = e.Event.Payload;
                var command = (string)payload["command"];
                var function = (string)payload["function"];

                if (command == "getExcludedKeys" || command == "setExcludedKeys")
                {
                    var keys = command == "setExcludedKeys"
                        ? BindingGenerator.SetExcludedKeys((payload["keys"] as JArray)?.Select(t => (string)t))
                        : BindingGenerator.ExcludedKeys();
                    string next = null;
                    try { if (Program.dpReader != null) next = BindingGenerator.SuggestCombo(Program.dpReader); }
                    catch (Exception ex) { Logger.Instance.LogMessage(TracingLevel.WARN, $"suggest: {ex.Message}"); }
                    Connection.SendToPropertyInspectorAsync(new JObject
                    {
                        ["command"] = "excludedKeys",
                        ["keys"] = new JArray(keys),
                        ["next"] = next,
                    });
                    return;
                }

                if (command == "setGamePath")
                {
                    var input = (string)payload["path"];
                    System.Threading.Tasks.Task.Run(() => SetGamePath(input));
                    return;
                }

                if (Program.dpReader == null) return;

                var overwrite = payload["overwrite"]?.Type == JTokenType.Boolean && (bool)payload["overwrite"];

                BindingGenerator.Result result;
                switch (command)
                {
                    case "generateBinding":
                        result = BindingGenerator.Generate(Program.dpReader, function, overwrite);
                        break;
                    case "resetBinding":
                        result = BindingGenerator.ResetToDefault(Program.dpReader, function);
                        break;
                    case "setBinding":
                        result = BindingGenerator.SetCustom(Program.dpReader, function, (string)payload["keyboard"], overwrite);
                        break;
                    case "removeBinding":
                        result = BindingGenerator.Remove(Program.dpReader, function);
                        break;
                    case "suggestBinding":
                        var combo = BindingGenerator.SuggestCombo(Program.dpReader);
                        result = new BindingGenerator.Result { Ok = combo != null, Keyboard = combo };
                        break;
                    default:
                        return;
                }

                ActionCatalog.Write(Program.dpReader);

                var entry = BindingGenerator.GeneratedBindings().FirstOrDefault(g => g.Function == function);

                Connection.SendToPropertyInspectorAsync(new JObject
                {
                    ["command"] = command + "Result",
                    ["function"] = function,
                    ["ok"] = result.Ok,
                    ["keyboard"] = result.Keyboard,
                    ["key"] = ActionCatalog.DisplayKey(result.Keyboard, "en-US"),
                    ["pending"] = result.Pending,
                    ["custom"] = command == "setBinding",
                    ["owned"] = entry != null && result.Ok && entry.Keyboard == result.Keyboard, // the key is now the plugin's
                    ["overwrite"] = entry?.Overwrite ?? false,
                    ["replaced"] = entry?.ReplacedKey,
                    ["message"] = result.Message,
                }).Wait();
            }
            catch (Exception ex)
            {
                Logger.Instance.LogMessage(TracingLevel.ERROR, $"OnSendToPlugin: {ex}");
            }
        }

        /// <summary>Checks the folder the user chose and reloads the game data.</summary>
        private void SetGamePath(string input)
        {
            void Reply(JObject o) => Connection.SendToPropertyInspectorAsync(o).Wait();
            try
            {
                var folder = GamePath.Save(input);
                if (folder == null)
                {
                    Reply(new JObject
                    {
                        ["command"] = "setGamePathResult",
                        ["ok"] = false,
                        ["path"] = input,
                        ["message"] = $"No Data.p4k found there. Choose the Star Citizen {GamePath.Channel} folder (the one that contains Data.p4k).",
                    });
                    return;
                }

                Reply(new JObject { ["command"] = "gamePathLoading", ["path"] = folder });
                Program.LoadGame();

                var count = Program.dpReader?.AllActions().Count() ?? 0;
                Reply(new JObject
                {
                    ["command"] = "setGamePathResult",
                    ["ok"] = count > 0,
                    ["path"] = folder,
                    ["message"] = count > 0 ? $"{count} actions loaded." : "Data.p4k was found but could not be read. Check pluginlog.log in the plugin folder.",
                });
            }
            catch (Exception ex)
            {
                Logger.Instance.LogMessage(TracingLevel.ERROR, $"SetGamePath: {ex}");
                Reply(new JObject { ["command"] = "setGamePathResult", ["ok"] = false, ["message"] = ex.Message });
            }
        }

        private void HandleFileNames()
        {
            _clickSound = null;
            if (File.Exists(settings.ClickSoundFilename))
            {
                try
                {
                    _clickSound = new CachedSound(settings.ClickSoundFilename);
                }
                catch (Exception ex)
                {
                    Logger.Instance.LogMessage(TracingLevel.FATAL, $"CachedSound: {settings.ClickSoundFilename} {ex}");

                    _clickSound = null;
                    settings.ClickSoundFilename = null;
                }
            }

            Connection.SetSettingsAsync(JObject.FromObject(settings)).Wait();
        }
    }
}
