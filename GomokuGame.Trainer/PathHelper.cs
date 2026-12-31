using System.IO;
using System;
using GomokuGame.Services;

namespace GomokuGame.Trainer
{
    /// <summary>
    /// Утилита для работы с путями сохранения нейросетей.
    /// </summary>
    public static class PathHelper
    {
        /// <summary>
        /// Полный путь к файлу сети в КОРНЕ хранилища:
        /// %Documents%\My Games\GomokuGame\{name}.json.
        /// Используется загрузкой матчей (match/matchlog) и legacy-сетями,
        /// сохранённым до разделения хранилища по плагинам.
        /// Сети, обученные тренером, лежат в подпапке плагина —
        /// см. <see cref="GetSavePath(string, string)"/>.
        /// </summary>
        /// <param name="name">Имя файла без расширения .json.</param>
        /// <returns>Полный путь к файлу сохранения.</returns>
        public static string GetSavePath(string name)
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "My Games", "GomokuGame", name + ".json");
        }

        /// <summary>
        /// Полный путь к файлу сети плагина:
        /// %Documents%\My Games\GomokuGame\[Имя плагина]\{name}.json.
        /// Тренер сохраняет обученные сети в папке обучающего плагина —
        /// там же они доступны игре и матчу как сети плагина
        /// (<see cref="PluginNetworkStore"/>).
        /// Имена плагина и сети проверяются на допустимость для файловой
        /// системы; служебные имена (settings/training) для сети запрещены —
        /// сохранение сети не должно затирать файлы настроек плагина.
        /// </summary>
        /// <param name="pluginName">Имя плагина (подпапка хранилища).</param>
        /// <param name="name">Имя файла сети без расширения .json.</param>
        /// <returns>Полный путь к файлу сохранения.</returns>
        /// <exception cref="FormatException">Недопустимое имя плагина или сети.</exception>
        public static string GetSavePath(string pluginName, string name)
        {
            if (!PluginNetworkStore.TryValidateName(
                    pluginName, out var pluginError, reservedNamesAllowed: true))
                throw new FormatException(
                    $"Имя плагина «{pluginName}» недопустимо для пути сохранения: {pluginError}");

            if (!PluginNetworkStore.TryValidateName(name, out var nameError))
                throw new FormatException(
                    $"Имя сети «{name}» недопустимо: {nameError}");

            return Path.Combine(
                PluginNetworkStore.RootDirectory, pluginName, name + ".json");
        }

        /// <summary>
        /// Найти файл сети по имени в подпапках плагинов хранилища:
        /// %Documents%\My Games\GomokuGame\[Имя плагина]\{name}.json.
        /// Тренер сохраняет обученные сети в папке обучающего плагина, а match/matchlog
        /// исторически ищут их только в корне — этот поиск закрывает разрыв.
        /// Служебные имена (settings/training) не рассматриваются как сети.
        /// </summary>
        /// <param name="name">Имя файла сети без расширения .json.</param>
        /// <returns>Полный путь к найденному файлу или null, если сеть не найдена.</returns>
        public static string? TryFindNetworkInPlugins(string name)
        {
            if (!PluginNetworkStore.TryValidateName(name, out _))
                return null;
            if (PluginNetworkStore.IsReservedFileName(name))
                return null;

            string root = PluginNetworkStore.RootDirectory;
            if (!Directory.Exists(root))
                return null;

            foreach (string pluginDir in Directory.GetDirectories(root))
            {
                string candidate = Path.Combine(pluginDir, name + ".json");
                if (File.Exists(candidate))
                    return candidate;
            }

            return null;
        }
    }
}
