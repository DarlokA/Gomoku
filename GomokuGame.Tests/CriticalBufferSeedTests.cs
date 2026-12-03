using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Полная воспроизводимость обучения: буфер критичных семплов сидируется
    /// от seed игрока (CriticalSampleBuffer.Reseed), поэтому две партии на
    /// одинаковом seed дают бит-в-бит одинаковые веса даже при Correction=Full,
    /// где в обучение подмешивается случайная выборка из буфера.
    /// </summary>
    [TestClass]
    public class CriticalBufferSeedTests
    {
        private static void AssertSameWeights(AiPlayer a, AiPlayer b)
        {
            Assert.AreEqual(a.Network.LayerCount, b.Network.LayerCount);

            for (int layer = 0; layer < a.Network.LayerCount; layer++)
            {
                var x = a.Network.GetLayer(layer);
                var y = b.Network.GetLayer(layer);

                for (int r = 0; r < x.OutputSize; r++)
                    CollectionAssert.AreEqual(
                        x.W[r], y.W[r],
                        $"Веса слоя {layer}, строки {r} разошлись");

                CollectionAssert.AreEqual(
                    x.B, y.B, $"Смещения слоя {layer} разошлись");
            }
        }

        [TestMethod]
        public void Same_Seed_Full_Correction_Produces_Identical_Weights()
        {
            // 4 партии подряд — чтобы буфер успел наполниться критичными
            // семплами и TrainMix реально дёргал Random.
            var first = AiPlayer.CreateFresh(42);
            var second = AiPlayer.CreateFresh(42);

            for (int game = 0; game < 4; game++)
            {
                var r1 = GameSession.PlayOneGame(first, 9, 5);
                var r2 = GameSession.PlayOneGame(second, 9, 5);

                Assert.AreEqual(r1.Winner, r2.Winner);
                Assert.AreEqual(r1.Moves, r2.Moves);
                Assert.AreEqual(r1.AverageLoss, r2.AverageLoss, 0.0);
            }

            AssertSameWeights(first, second);
            Assert.AreEqual(
                first.CriticalBuffer.BufferSize,
                second.CriticalBuffer.BufferSize);
        }

        [TestMethod]
        public void Reseed_Makes_TrainMix_Selection_Deterministic()
        {
            // Два буфера с одинаковым содержимым и одинаковым сидом:
            // TrainMix должен давать одинаковый loss-прогон на одной сети-этalone
            // (порядок выбора семплов из Random совпадает).
            var bufferA = new CriticalSampleBuffer();
            var bufferB = new CriticalSampleBuffer();
            bufferA.Reseed(11);
            bufferB.Reseed(11);

            for (int i = 0; i < 8; i++)
            {
                var states = new[]
                {
                    new double[] { i, 1 },
                    new double[] { i, 2 },
                    new double[] { i, 3 },
                    new double[] { i, 4 }
                };
                long key = CriticalSampleBuffer.ComputeKey(states[0]);
                bufferA.AddOrUpdate(states, 0.9, 2.0, key);
                bufferB.AddOrUpdate(states, 0.9, 2.0, key);
            }

            // Одна и та же сеть-копия для обеих подмесей.
            var net1 = CreateSmallNetwork(7);
            var net2 = CreateSmallNetwork(7);

            bufferA.TrainMix((s, t, lr) => net1.TrainOnExample(s, t, lr), 0.1, 4);
            bufferB.TrainMix((s, t, lr) => net2.TrainOnExample(s, t, lr), 0.1, 4);

            var l1 = net1.GetLayer(0);
            var l2 = net2.GetLayer(0);
            CollectionAssert.AreEqual(l1.W[0], l2.W[0]);
            CollectionAssert.AreEqual(l1.B, l2.B);
        }

        [TestMethod]
        public void Different_Seed_Produces_Different_TrainMix_Result()
        {
            // Контрольный обратный случай: без одинакового сида результат
            // не обязан совпадать.
            var bufferA = new CriticalSampleBuffer();
            var bufferB = new CriticalSampleBuffer();
            bufferA.Reseed(11);
            bufferB.Reseed(12);

            for (int i = 0; i < 16; i++)
            {
                var states = new[]
                {
                    new double[] { i, 1 },
                    new double[] { i, 2 },
                    new double[] { i, 3 },
                    new double[] { i, 4 }
                };
                long key = CriticalSampleBuffer.ComputeKey(states[0]);
                bufferA.AddOrUpdate(states, 0.9, 2.0, key);
                bufferB.AddOrUpdate(states, 0.9, 2.0, key);
            }

            var net1 = CreateSmallNetwork(7);
            var net2 = CreateSmallNetwork(7);

            bufferA.TrainMix((s, t, lr) => net1.TrainOnExample(s, t, lr), 0.1, 4);
            bufferB.TrainMix((s, t, lr) => net2.TrainOnExample(s, t, lr), 0.1, 4);

            var l1 = net1.GetLayer(0);
            var l2 = net2.GetLayer(0);

            bool identical = true;
            for (int i = 0; i < l1.W[0].Length; i++)
                if (l1.W[0][i] != l2.W[0][i]) identical = false;

            Assert.IsFalse(identical,
                "При разных сидах подмесь выбрала те же семплы в том же порядке — проверка неинформативна");
        }

        [TestMethod]
        public void Clone_Is_Deterministic_With_Full_Correction()
        {
            // Клоны на одинаковом сиде после одинаковых партий — идентичны.
            var basePlayer = AiPlayer.CreateFresh(7);

            var first = basePlayer.Clone(99);
            var second = basePlayer.Clone(99);

            for (int game = 0; game < 3; game++)
            {
                GameSession.PlayOneGame(first, 9, 5);
                GameSession.PlayOneGame(second, 9, 5);
            }

            AssertSameWeights(first, second);
        }

        [TestMethod]
        public void Plugin_Path_Full_Correction_Matches_Direct_Path()
        {
            // Тот же тест эквивалентности, что и раньше, но теперь БЕЗ
            // ограничения Correction = Off: плагинный путь и прямой путь
            // на одинаковом seed дают бит-в-бит одинаковые веса с полным
            // режимом коррекции (подмесь буфера детерминирована сидом).
            var direct = AiPlayer.CreateFresh(42);
            var viaPlugin = AiPlayer.CreateFresh(42);
            // Тот же сидированный буфер, что у игрока: порядок подмеси
            // TrainMix должен совпасть с прямым путём.
            viaPlugin.MovePlugin = new GradeMainNetworkPlugin(
                viaPlugin.Network, criticalBuffer: viaPlugin.CriticalBuffer);

            GameResult r1 = default, r2 = default;
            for (int game = 0; game < 3; game++)
            {
                r1 = GameSession.PlayOneGame(direct, 9, 5);
                r2 = GameSession.PlayOneGame(viaPlugin, 9, 5);

                // Замер после КАЖДОЙ партии: если пути разойдутся,
                // будет видно, на какой именно партии это случилось.
                Assert.AreEqual(r1.Winner, r2.Winner, $"Партия {game}: победитель");
                Assert.AreEqual(r1.Moves, r2.Moves, $"Партия {game}: число ходов");
                Assert.AreEqual(r1.AverageLoss, r2.AverageLoss, 0.0, $"Партия {game}: loss");
                Assert.AreEqual(
                    ReferenceHash.WeightsChecksum(direct.Network),
                    ReferenceHash.WeightsChecksum(viaPlugin.Network),
                    $"Партия {game}: веса разошлись");
            }

            Assert.AreEqual(r1.Winner, r2.Winner);
            Assert.AreEqual(r1.Moves, r2.Moves);
            Assert.AreEqual(r1.AverageLoss, r2.AverageLoss, 0.0);

            AssertSameWeights(direct, viaPlugin);
        }

        private static NeuralNetwork CreateSmallNetwork(int seed)
        {
            var layer = new Layer(2, 1, ActivationType.Linear, new Random(seed));
            layer.W[0][0] = 0.3;
            layer.W[0][1] = -0.2;
            layer.B[0] = 0.1;
            return new NeuralNetwork(layer);
        }
    }
}
