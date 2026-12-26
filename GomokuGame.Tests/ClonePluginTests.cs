using System;
using System.IO;
using System.Threading;
using GomokuGame.AI;
using GomokuGame.AI.Configuration;
using GomokuGame.AI.Plugins;
using GomokuGame.Plugins.DiscountedWithShaping;
using GomokuGame.Plugins.TdOutcome;
using GomokuGame.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Клонирование игрока через сериализацию состояния в JSON в памяти
    /// (AiPlayer.Clone → NetworkSerializer.ToJson/FromJson): клон получает копию
    /// сети, настроек, статистики, буфера и подключённого обучающего плагина
    /// (дескриптор восстанавливает плагин по имени из JSON поверх новой сети).
    /// </summary>
    [TestClass]
    public class ClonePluginTests
    {
        private static string TempNetworkPath() =>
            Path.Combine(Path.GetTempPath(),
                $"gomoku_clone_test_{Guid.NewGuid():N}.json");

        /// <summary>
        /// PluginLoader.PluginsDirectory — глобальное состояние, и другой тест
        /// (Loader_Does_Not_Throw_On_Missing_Directory) мог выставить его в
        /// несуществующую папку. Восстанавливаем Deploy\Plugins и перезагружаем
        /// загрузчик, пока дескрипторы не появятся (гонка параллельных тестов).
        /// </summary>
        internal static void EnsureRealPluginsLoaded()
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                var dir = FindPluginsDirectory();
                if (dir != null)
                {
                    PluginLoader.PluginsDirectory = dir;
                    PluginLoader.Refresh();
                    if (PluginLoader.LoadPlugins().Count > 0)
                        return;
                }

                Thread.Sleep(25);
            }

            Assert.Fail("Не удалось загрузить дескрипторы плагинов из Deploy\\Plugins");
        }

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

        [TestMethod]
        public void Clone_Copies_Plugin_Settings_And_Buffers_Independently()
        {
            EnsureRealPluginsLoaded();

            var parent = TrainingPlayerFactory.CreateWithPlugin(42);
            parent.LearningRate = 0.05;
            GameSession.PlayOneGame(parent, 9, 9, 5);
            Assert.IsTrue(parent.CriticalBuffer.BufferSize > 0,
                "Фикстура: буфер плагина непустой до клонирования");

            var clone = parent.Clone(99);

            Assert.IsInstanceOfType(clone.MovePlugin, typeof(DiscountedWithShapingPlugin),
                "Clone должен переносить обучающий плагин родителя");
            Assert.AreEqual(parent.LearningRate, clone.LearningRate);
            Assert.AreEqual(parent.Discount, clone.Discount);
            Assert.AreEqual(parent.CriticalBuffer.BufferSize, clone.CriticalBuffer.BufferSize,
                "Буфер клона должен быть восстановлен из JSON");
            Assert.AreEqual(ReferenceHash.WeightsChecksum(parent.Network),
                ReferenceHash.WeightsChecksum(clone.Network),
                "Веса клона должны совпадать с родителем");
            Assert.AreNotSame(clone.Network, parent.Network,
                "Сеть клона должна быть независимой");
            Assert.AreNotSame(clone.CriticalBuffer, parent.CriticalBuffer,
                "Буфер клона должен быть независимым");
        }

        [TestMethod]
        public void Clone_Without_Plugin_Stays_Pluginless()
        {
            var parent = AiPlayer.CreateFresh(42);
            var clone = parent.Clone(99);

            Assert.IsNull(clone.MovePlugin,
                "Клон игрока без плагина остаётся без плагина");
        }

        [TestMethod]
        public void SaveLoad_Restores_Plugin_And_Settings()
        {
            EnsureRealPluginsLoaded();

            var ai = AiPlayer.CreateFresh(42);
            ai.MovePlugin = new DiscountedWithShapingPlugin(
                ai.Network, criticalBuffer: ai.CriticalBuffer);
            ai.LearningRate = 0.05;
            ai.Discount = 0.7;
            GameSession.PlayOneGame(ai, 9, 9, 5);

            string path = TempNetworkPath();
            try
            {
                NetworkSerializer.Save(ai, path);
                var loaded = NetworkSerializer.Load(path);

                Assert.IsNotNull(loaded);
                Assert.IsInstanceOfType(loaded!.MovePlugin, typeof(DiscountedWithShapingPlugin),
                    "Load должен восстановить плагин по имени дескриптора из JSON");
                Assert.AreEqual(ai.LearningRate, loaded.LearningRate);
                Assert.AreEqual(ai.Discount, loaded.Discount);
                Assert.AreEqual(ai.CriticalBuffer.BufferSize, loaded.CriticalBuffer.BufferSize);
                Assert.AreEqual(ReferenceHash.WeightsChecksum(ai.Network),
                    ReferenceHash.WeightsChecksum(loaded.Network));
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [TestMethod]
        public void Clone_Copies_TdOutcome_Q_Plugin()
        {
            EnsureRealPluginsLoaded();

            var parent = AiPlayer.CreateFresh(42, QBoardTopology.Create());
            parent.MovePlugin = new TdOutcomePlugin(parent.Network, criticalBuffer: parent.CriticalBuffer);
            GameSession.PlayOneGame(parent, 9, 9, 5);

            var clone = parent.Clone(99);

            Assert.IsInstanceOfType(clone.MovePlugin, typeof(TdOutcomePlugin),
                "Clone должен переносить Q-плагин TdOutcome");
            Assert.AreNotSame(clone.MovePlugin, parent.MovePlugin,
                "Плагин клона должен быть отдельным экземпляром");
            Assert.AreEqual(parent.CriticalBuffer.BufferSize, clone.CriticalBuffer.BufferSize,
                "Буфер Q-плагина восстановлен из JSON");

            // Клон Q-сети реально ходит (сеть клона 243→81, не путается с 324).
            var field = Playfield.Create(9, 9, 5, (_, _) => PlayfieldCell.Empty);
            var move = clone.MovePlugin!.ChooseMove(field);
            Assert.IsNotNull(move, "Q-плагин клона должен выбрать ход на пустой доске");
        }

        [TestMethod]
        [Timeout(120_000)]
        public void League_Snapshot_With_Q_Plugin_Plays()
        {
            // TrainManyLeague делает снимок learner.Clone(987654): снимок обязан
            // унаследовать Q-плагин, иначе не сможет ходить (прямой путь AiPlayer —
            // StateEncoder 324, а Q-сеть ждёт 243).
            EnsureRealPluginsLoaded();

            var ai = AiPlayer.CreateFresh(42, QBoardTopology.Create());
            ai.MovePlugin = new TdOutcomePlugin(ai.Network, criticalBuffer: ai.CriticalBuffer);

            var stats = GameSession.TrainManyLeague(
                ai, games: 2, 9, 9, 5, warmupGames: 0, snapshotEvery: 2);

            Assert.AreEqual(2, stats.GamesPlayed,
                "league-снимок с Q-плагином должен смог ходить и доиграть партии");
        }
    }
}