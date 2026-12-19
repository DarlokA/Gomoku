using System;
using System.IO;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Plugins.DiscountedWithShaping;
using GomokuGame.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Шаг 3 чистого API: буфер критичных семплов принадлежит обучающему
    /// плагину, сериализация сети сохраняет активный буфер обучения
    /// (фасад <see cref="AiPlayer.CriticalBuffer"/>: буфер плагина,
    /// когда он подключён). Формат файла сети не
    /// менялся — старые *.json совместимы.
    /// </summary>
    [TestClass]
    public class PluginBufferOwnershipTests
    {
        private const int Seed = 42;
        private const int BufferSeed = Seed ^ 0x5EED;

        private static string TempNetworkPath() =>
            Path.Combine(Path.GetTempPath(),
                $"gomoku_buf_test_{Guid.NewGuid():N}.json");

        [TestMethod]
        public void Save_Via_Plugin_Path_Persists_Plugin_Buffer()
        {
            // Сохранение берёт снимок с активного (плагинового) буфера;
            // загрузка кладёт его в буфер игрока (формат не менялся),
            // передача новому плагину восстанавливает состояние обучения.
            var ai = AiPlayer.CreateFresh(Seed);
            var plugin = new DiscountedWithShapingPlugin(ai.Network);
            plugin.CriticalBuffer.Reseed(BufferSeed);
            ai.MovePlugin = plugin;

            GameSession.PlayOneGame(ai, 9, 9, 5);
            Assert.IsTrue(plugin.CriticalBuffer.BufferSize > 0,
                "Фикстура: буфер плагина непустой до сохранения");

            string path = TempNetworkPath();
            try
            {
                NetworkSerializer.Save(ai, path);

                var loaded = NetworkSerializer.Load(path);
                Assert.IsNotNull(loaded);

                // Снимок сохранён именно с буфера плагина.
                Assert.AreEqual(plugin.CriticalBuffer.BufferSize,
                    loaded.CriticalBuffer.BufferSize,
                    "Буфер восстановлен из файла в том же объёме");
                Assert.AreEqual(plugin.CriticalBuffer.LearnedSamplesCount,
                    loaded.CriticalBuffer.LearnedSamplesCount);

                var plugin2 = new DiscountedWithShapingPlugin(loaded.Network);
                plugin2.CriticalBuffer.RestoreState(
                    loaded.CriticalBuffer.Snapshot(),
                    loaded.CriticalBuffer.LearnedSamplesCount,
                    loaded.CriticalBuffer.TotalAttemptsToLearn);
                loaded.MovePlugin = plugin2;

                Assert.AreEqual(
                    ReferenceHash.WeightsChecksum(ai.Network),
                    ReferenceHash.WeightsChecksum(loaded.Network),
                    "Веса после save/load совпали");
                Assert.AreEqual(plugin.CriticalBuffer.BufferSize,
                    loaded.CriticalBuffer.BufferSize,
                    "Активный буфер после передачи плагину — тот же объём");

                // Продолжение обучения через плагин работает на восстановленном буфере.
                var result = GameSession.PlayOneGame(loaded, 9, 9, 5);
                Assert.IsTrue(result.AverageLoss > 0,
                    "Продолжение обучения после save/load даёт ненулевой loss");
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void CriticalBuffer_Follows_Plugin_Connection()
        {
            // AiPlayer.CriticalBuffer — фасад активного буфера обучения:
            // без плагина — собственный буфер игрока, с обучающим плагином —
            // буфер плагина. Сериализация и статистика работают через него
            // и не знают, кому буфер принадлежит.
            var ai = AiPlayer.CreateFresh(5);

            var ownBuffer = ai.CriticalBuffer;
            Assert.AreSame(ownBuffer, ai.CriticalBuffer,
                "Без плагина активный буфер — собственный буфер игрока");

            var plugin = new DiscountedWithShapingPlugin(ai.Network);
            ai.MovePlugin = plugin;

            Assert.AreSame(plugin.CriticalBuffer, ai.CriticalBuffer,
                "С обучающим плагином активный буфер — буфер плагина");
            Assert.AreNotSame(ownBuffer, ai.CriticalBuffer,
                "Прежний собственный буфер игрока больше не активен");
        }
    }
}
