using System;
using System.Collections.Generic;
using System.IO;
using BmFont;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.GameData;

namespace GreekTranslation
{
    /// <summary>Adds Greek (Ελληνικά) as a custom game language: fonts with Greek letters plus translated text files.</summary>
    public class ModEntry : Mod
    {
        private const string LanguageCode = "el";
        private const string FontAsset = "Fonts/GreekTest";      // BMFont used by SpriteText (titles, menus)
        private const string FontPageAsset = "Fonts/GreekTest_0";
        private const string ButtonAsset = "Mods/Nosfer82.StardewGreek/Button";

        /// <summary>Game asset name (without locale) -> translated values, from translations/**/*.json.</summary>
        private readonly Dictionary<string, Dictionary<string, string>> translations = new(StringComparer.OrdinalIgnoreCase);

        public override void Entry(IModHelper helper)
        {
            string root = Path.Combine(helper.DirectoryPath, "translations");
            if (Directory.Exists(root))
            {
                foreach (string file in Directory.GetFiles(root, "*.json", SearchOption.AllDirectories))
                {
                    string rel = Path.GetRelativePath(helper.DirectoryPath, file).Replace('\\', '/');
                    string asset = Path.ChangeExtension(Path.GetRelativePath(root, file), null).Replace('\\', '/');
                    var data = helper.Data.ReadJsonFile<Dictionary<string, string>>(rel);
                    if (data != null)
                        this.translations[asset] = data;
                }
            }
            this.Monitor.Log($"Loaded Greek text for {this.translations.Count} game files.", LogLevel.Info);

            helper.Events.Content.AssetRequested += this.OnAssetRequested;
        }

        private static bool IsGreekActive()
        {
            return LocalizedContentManager.CurrentLanguageCode == LocalizedContentManager.LanguageCode.mod
                && LocalizedContentManager.CurrentModLanguage?.LanguageCode == LanguageCode;
        }

        private void OnAssetRequested(object sender, AssetRequestedEventArgs e)
        {
            // language definition
            if (e.NameWithoutLocale.IsEquivalentTo("Data/AdditionalLanguages"))
            {
                e.Edit(asset =>
                {
                    var list = asset.GetData<List<ModLanguage>>();
                    list.Add(new ModLanguage
                    {
                        Id = "Nosfer82.StardewGreek_Greek",
                        LanguageCode = LanguageCode,
                        ButtonTexture = ButtonAsset,
                        UseLatinFont = false,
                        FontFile = FontAsset,
                        FontPixelZoom = 3f,
                        FontApplyYOffset = false,
                        NumberComma = ".",
                        TimeFormat = "[HOURS_24_00]:[MINUTES]",
                        ClockTimeFormat = "[HOURS_24_00]:[MINUTES]",
                        ClockDateFormat = "[DAY_OF_WEEK] [DAY_OF_MONTH]"
                    });
                });
                return;
            }

            // assets the language needs
            if (e.Name.IsEquivalentTo(ButtonAsset))
                e.LoadFromModFile<Texture2D>("assets/button.png", AssetLoadPriority.Exclusive);
            else if (e.Name.IsEquivalentTo(FontAsset))
                e.LoadFromModFile<XmlSource>("assets/GreekTest.fnt", AssetLoadPriority.Exclusive);
            else if (e.Name.IsEquivalentTo(FontPageAsset) || e.Name.Name.EndsWith("GreekTest_0", StringComparison.OrdinalIgnoreCase))
                e.LoadFromModFile<Texture2D>("assets/GreekTest_0.png", AssetLoadPriority.Exclusive);
            else if (e.Name.IsEquivalentTo("Fonts/SpriteFont1." + LanguageCode))
                e.LoadFromModFile<SpriteFont>("assets/SpriteFont1.el.xnb", AssetLoadPriority.Exclusive);
            else if (e.Name.IsEquivalentTo("Fonts/SmallFont." + LanguageCode))
                e.LoadFromModFile<SpriteFont>("assets/SmallFont.el.xnb", AssetLoadPriority.Exclusive);

            // translated text
            string locale = e.Name.LocaleCode;
            string baseName = e.NameWithoutLocale.BaseName;
            if (!this.translations.TryGetValue(baseName, out var text))
                return;

            // The game asks for "<asset>.el": provide the whole Greek file (English base + Greek values). Only editing
            // here isn't enough, since SMAPI would then fall back to the English file it already has in memory.
            if (string.Equals(locale, LanguageCode, StringComparison.OrdinalIgnoreCase))
            {
                e.LoadFrom(() =>
                {
                    var english = Game1.content.Load<Dictionary<string, string>>(baseName, LocalizedContentManager.LanguageCode.en);
                    var data = new Dictionary<string, string>(english);
                    foreach (var pair in text)
                    {
                        if (data.ContainsKey(pair.Key))
                            data[pair.Key] = pair.Value;
                    }
                    return data;
                }, AssetLoadPriority.Medium);
                return;
            }

            // some code loads the base asset directly while Greek is active
            if (string.IsNullOrEmpty(locale) && IsGreekActive())
            {
                e.Edit(asset =>
                {
                    var data = asset.AsDictionary<string, string>().Data;
                    foreach (var pair in text)
                    {
                        if (data.ContainsKey(pair.Key))
                            data[pair.Key] = pair.Value;
                    }
                }, AssetEditPriority.Late);
            }
        }
    }
}
