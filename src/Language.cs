using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;

namespace GradientWallpaper
{
    internal enum TextKey
    {
        Language, Subtitle, DayCycle, BackToNow, EnergySaver, Speed, Startup, Open, Exit,
        SettingsRead, LanguageSave, ModeSave, SpeedSave, StartupSave, EnabledSave, WallpaperError,
        LiveFallback, Pending, LiveActive, EcoActive, Disabled, Enable, Pause, Preview, Now,
        PreviewTime, PreviewHelp, Night, Dawn, Morning, Day, Evening, Sunset, On
    }

    internal sealed class Language
    {
        public static readonly IReadOnlyList<Language> All = Array.AsReadOnly(new[]
        {
            new Language("ru-RU", "ru"), new Language("en-GB", "gb"),
            new Language("sr-Cyrl-RS", "rs"), new Language("kk-KZ", "kz"),
            new Language("de-DE", "de"), new Language("fr-FR", "fr"),
            new Language("ja-JP", "jp"), new Language("zh-CN", "cn")
        });

        private readonly Dictionary<string, string> strings = new Dictionary<string, string>(StringComparer.Ordinal);
        public readonly CultureInfo Culture;
        public readonly string Flag;

        private Language(string code, string flag)
        {
            Culture = CultureInfo.GetCultureInfo(code);
            Flag = flag;
            string resource = "Locales." + code + ".txt";
            using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    int separator = line.IndexOf('=');
                    if (separator > 0)
                        strings.Add(line.Substring(0, separator), line.Substring(separator + 1));
                }
            }
        }

        public string Name { get { return strings["Name"]; } }
        public string this[TextKey key] { get { return strings[key.ToString()]; } }
        public static Language Default { get { return All[0]; } }

        public static Language Find(string code)
        {
            foreach (Language language in All)
                if (String.Equals(language.Culture.Name, code, StringComparison.OrdinalIgnoreCase)) return language;
            return Default;
        }
    }
}
