using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace MyKeys
{
    public static class LangUtil
    {
        private static Dictionary<string, string> langDict = new Dictionary<string, string>();

        internal static bool HasLang => langDict.Count > 0;

        internal static string GetLang(string key)
        {
            if (langDict != null && langDict.TryGetValue(key, out var value))
                return value;
            return key;
        }

        /// <summary>
        /// 读取语言文件，返回字典
        /// </summary>
        /// <param name="filePath">语言文件路径</param>
        /// <returns>语言字典</returns>
        internal static void LoadLangFile(string filePath)
        {
            var dict = new Dictionary<string, string>();

            if (!File.Exists(filePath))
                return;

            var lines = File.ReadAllLines(filePath);
            var regex = new Regex(@"^\[(.+?)\]\s*(.*)$");
            foreach (var line in lines)
            {
                var match = regex.Match(line.Trim());
                if (match.Success)
                {
                    var key = match.Groups[1].Value.Trim();
                    var value = match.Groups[2].Value.Trim();
                    if (value == "")
                        value = key;
                    dict[key] = value;
                }
            }

            langDict = dict;
        }

        internal static string LoadLangSetting()
        {
            return System.Configuration.ConfigurationManager.AppSettings["LangFile"];
        }

        /// <summary>
        /// 保存语言设置到配置文件（使用相对路径）
        /// </summary>
        /// <param name="langFile">语言文件路径</param>
        internal static void SaveLangSetting(string langFile)
        {
            // 转为相对路径
            string baseDir = System.AppDomain.CurrentDomain.BaseDirectory;
            string refPath = langFile.StartsWith(baseDir) ? langFile.Substring(baseDir.Length) : langFile;

            var config = System.Configuration.ConfigurationManager.OpenExeConfiguration(System.Configuration.ConfigurationUserLevel.None);
            if (config.AppSettings.Settings["LangFile"] == null)
                config.AppSettings.Settings.Add("LangFile", refPath);
            else
                config.AppSettings.Settings["LangFile"].Value = refPath;
            config.Save(System.Configuration.ConfigurationSaveMode.Modified);
            System.Configuration.ConfigurationManager.RefreshSection("appSettings");
        }

    }
}