using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GomokuGame.AI;
using GomokuGame.AI.Configuration;

namespace GomokuGame.Services
{
    /// <summary>
    /// Хранилище сетей игрового плагина. Сети плагина лежат в подпапке с
    /// именем плагина: <c>Документы\My Games\GomokuGame\[Имя плагина]\*.json</c>.
    ///
    /// Это позволяет плагину с сетями выбирать ТОЛЬКО совместимые с ним сети
    /// (свою топологию) и не смешивать их с сетями других плагинов и с сетями
    /// левого хранения (корень <c>...\GomokuGame\</c>).
    ///
    /// Хелпер живёт в <c>GomokuGame.Network</c>, чтобы проекты-плагины
    /// (отдельные DLL) могли им пользоваться без ссылки на приложение.
    /// </summary>
    public static class PluginNetworkStore
    {
        /// <summary>Имя файла игровых настроек плагина (не сеть!).</summary>
        public const string SettingsFileName = "settings.json";

        /// <summary>Имя файла настроек обучения плагина (не сеть!).</summary>
        public const string TrainingSettingsFileName = "training.json";

        /// <summary>Корень пользовательских данных игры.</summary>
        public static string RootDirectory =>
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "My Games",
                "GomokuGame");

        public const int MaxNameLength = 128;

        /// <summary>
        /// Проверить имя папки плагина или имени сети для безопасного
        /// использования в имени файла/каталога.
        /// </summary>
        public static bool TryValidateName(
            string? name,
            out string error,
            bool reservedNamesAllowed = false)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                error = "Имя не задано.";
                return false;
            }

            if (name.Length > MaxNameLength)
            {
                error = $"Имя длиннее {MaxNameLength} символов.";
                return false;
            }

            if (name is "." or ".."
                || name.EndsWith('.')
                || name.EndsWith(' ')
                || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || name.IndexOfAny(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' }) >= 0)
            {
                error = "Имя содержит недопустимые символы или завершается точкой/пробелом.";
                return false;
            }

            if (name.Any(char.IsControl))
            {
                error = "Имя содержит управляющие символы.";
                return false;
            }

            string stem = name.Split('.')[0].ToUpperInvariant();
            if (stem is "CON" or "PRN" or "AUX" or "NUL"
                || (stem.Length == 4 && stem.StartsWith("COM", StringComparison.Ordinal)
                    && char.IsDigit(stem[3]))
                || (stem.Length == 4 && stem.StartsWith("LPT", StringComparison.Ordinal)
                    && char.IsDigit(stem[3])))
            {
                error = "Имя зарезервировано файловой системой Windows.";
                return false;
            }

            if (!reservedNamesAllowed
                && (IsReservedFileName(name)))
            {
                error = "Имя является служебным именем настроек плагина.";
                return false;
            }

            error = "";
            return true;
        }

        public static void ValidatePluginName(string? pluginName)
        {
            if (!TryValidateName(pluginName, out var error, reservedNamesAllowed: true))
                throw new ArgumentException(
                    $"Недопустимое имя плагина «{pluginName}»: {error}",
                    nameof(pluginName));
        }

        public static void ValidateNetworkName(string? networkName)
        {
            if (!TryValidateName(networkName, out var error))
                throw new ArgumentException(
                    $"Недопустимое имя сети «{networkName}»: {error}",
                    nameof(networkName));
        }

        /// <summary>Папка сетей конкретного плагина.</summary>
        public static string PluginDirectory(string pluginName)
        {
            ValidatePluginName(pluginName);

            return Path.Combine(RootDirectory, pluginName);
        }

        /// <summary>Полный путь к файлу сети плагина (без создания папки).</summary>
        public static string NetworkPath(string pluginName, string networkName)
        {
            ValidatePluginName(pluginName);
            ValidateNetworkName(networkName);
            return Path.Combine(PluginDirectory(pluginName), networkName + ".json");
        }

        /// <summary>
        /// Путь к JSON-файлу игровых настроек плагина:
        /// <c>...\GomokuGame\[Имя плагина]\settings.json</c>.
        /// </summary>
        public static string SettingsPath(string pluginName) =>
            Path.Combine(PluginDirectory(pluginName), SettingsFileName);

        /// <summary>
        /// Путь к JSON-файлу настроек ОБУЧЕНИЯ плагина:
        /// <c>...\GomokuGame\[Имя плагина]\training.json</c>. Его читает
        /// CLI-тренер по ключу <c>settings:&lt;путь&gt;</c>.
        /// </summary>
        public static string TrainingSettingsPath(string pluginName) =>
            Path.Combine(PluginDirectory(pluginName), TrainingSettingsFileName);

        /// <summary>
        /// Служебное ли имя файла (настройки плагина, а не сеть). Сравнение
        /// без учёта регистра — файловая система Windows регистронезависима.
        /// </summary>
        public static bool IsReservedFileName(string fileNameWithoutExtension) =>
            string.Equals(fileNameWithoutExtension, "settings", StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileNameWithoutExtension, "training", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Имена сетей плагина (без .json), отсортированные. Пустой список,
        /// если папка плагина отсутствует или пуста.
        /// Служебные файлы настроек плагина (<c>settings.json</c>,
        /// <c>training.json</c>) в список сетей НЕ попадают.
        /// </summary>
        public static IReadOnlyList<string> GetNetworkNames(string pluginName)
        {
            var dir = PluginDirectory(pluginName);
            if (!Directory.Exists(dir))
                return Array.Empty<string>();

            return Directory.GetFiles(dir, "*.json")
                .Select(Path.GetFileNameWithoutExtension)
                .Where(n => !string.IsNullOrEmpty(n) && !IsReservedFileName(n!))
                .Cast<string>()
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// Загрузить сеть плагина; если файла нет — создать новую с заданной
        /// топологией. Путь к файлу проставляется игроку (Save работает).
        /// </summary>
        public static AiPlayer LoadOrCreate(
            string pluginName,
            string networkName,
            int seed = 0,
            NetworkTopology? topology = null)
        {
            var path = NetworkPath(pluginName, networkName);
            return AiPlayer.LoadOrCreate(path, seed, topology);
        }

        /// <summary>
        /// Создать папку сетей плагина (если ещё нет). Вызывается при первом
        /// сохранении, чтобы не плодить пустые папки у плагинов без сетей.
        /// </summary>
        public static void EnsureDirectory(string pluginName)
        {
            Directory.CreateDirectory(PluginDirectory(pluginName));
        }
    }
}