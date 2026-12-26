using GomokuGame.AI.Plugins;
using GomokuGame.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Интеграционная проверка загрузчика плагинов: реальные DLL из
    /// <c>Deploy\Plugins</c> (или bin\...\Plugins) грузятся через
    /// <see cref="PluginLoader"/>, и их дескрипторы доступны UI.
    ///
    /// Папка плагинов ищется поиском вверх от сборки теста до корня
    /// репозитория; если плагины не выложены — тест становится
    /// неопределённым (не провальным), чтобы не ломать чистую сборку.
    /// </summary>
    [TestClass]
    public class PluginLoaderTests
    {
        private const string BotPluginName = "ThreatBlockBot";

        /// <summary>Плагины-режимы обучения (имя = режим обучения).</summary>
        private static readonly string[] TrainingPluginNames =
        {
            "LineLengthOnly",
            "DiscountedOutcome",
            "DiscountedWithShaping",
            "AttackDefenseShaping",
            "LocalTactical",
            "OutcomeCorrection",
            "TdOutcome",
            "OpponentMoves"
        };

        [TestMethod]
        public void Loader_Finds_Both_Plugins_And_Creates_Them()
        {
            var pluginsDir = FindPluginsDirectory();
            if (pluginsDir == null)
                Assert.Inconclusive(
                    "Папка плагинов не найдена — соберите решение (Deploy\\Plugins).");

            PluginLoader.PluginsDirectory = pluginsDir;
            PluginLoader.Refresh();

            var plugins = PluginLoader.LoadPlugins();

            Assert.IsTrue(
                plugins.Any(p => p.Name == BotPluginName),
                $"Бот-плагин не загружен. Найдено: {string.Join(", ", plugins.Select(p => p.Name))}");

            foreach (string trainingName in TrainingPluginNames)
            {
                Assert.IsTrue(
                    plugins.Any(p => p.Name == trainingName),
                    $"Плагин «{trainingName}» не загружен. Найдено: {string.Join(", ", plugins.Select(p => p.Name))}");
            }

            // Бот: без сетей, не обучается, создаётся.
            var bot = PluginLoader.FindPlugin(BotPluginName);
            Assert.IsNotNull(bot);
            Assert.IsFalse(bot!.HasNetworks, "Бот не работает с сетями");
            Assert.IsFalse(bot.SupportsTraining, "Бот не поддерживает обучение");
            Assert.IsNull(bot.TrainingSettingsPath, "У бота нет JSON-настроек обучения");
            Assert.AreEqual(0, bot.GetAvailableNetworks().Count);
            Assert.IsNotNull(bot.CreatePlugin(null), "Бот должен создаваться");

            // Плагины-режимы: с сетями, обучаются, создаются (load or create в папке плагина).
            foreach (string trainingName in TrainingPluginNames)
            {
                var net = PluginLoader.FindPlugin(trainingName);
                Assert.IsNotNull(net, $"Дескриптор «{trainingName}» не найден");
                Assert.IsTrue(net!.HasNetworks, $"{trainingName}: работает с сетями");
                Assert.IsTrue(net.SupportsTraining, $"{trainingName}: поддерживает обучение");
                Assert.IsFalse(string.IsNullOrWhiteSpace(net.TrainingSettingsPath),
                    $"{trainingName}: указывает JSON-файл настроек обучения");
                Assert.IsNotNull(net.CreatePlugin(null), $"{trainingName}: должен создаваться");
            }
        }

        [TestMethod]
        public void Loader_Does_Not_Throw_On_Missing_Directory()
        {
            // Папка задаётся глобально (PluginLoader.PluginsDirectory) —
            // восстанавливаем её в finally, иначе параллельные тесты,
            // зависящие от реального загрузчика, получают пустой кэш.
            var previous = PluginLoader.PluginsDirectory;
            try
            {
                PluginLoader.PluginsDirectory =
                    Path.Combine(Path.GetTempPath(), "no_such_plugins_dir_" + System.Guid.NewGuid());
                PluginLoader.Refresh();

                var plugins = PluginLoader.LoadPlugins();   // не должен бросить

                Assert.AreEqual(0, plugins.Count, "Нет папки — пустой список");
            }
            finally
            {
                PluginLoader.PluginsDirectory = previous;
                PluginLoader.Refresh();
            }
        }

        /// <summary>
        /// Поиск папки плагинов: поднимаемся от сборки теста вверх к корню
        /// репозитория и берём Deploy\Plugins (fallback — bin\...\Plugins
        /// главного проекта не рассматриваем, Deploy — канонический путь).
        /// </summary>
        private static string? FindPluginsDirectory()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);

            for (int i = 0; i < 10 && dir != null; i++, dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "Deploy", "Plugins");
                if (Directory.Exists(candidate))
                    return candidate;
            }

            return null;
        }
    }
}