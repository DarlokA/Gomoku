using System;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Проверка сценария «плагин с собственным обучением проходит партию и
    /// обучается через существующий GameSession» — БЕЗ нейросети.
    ///
    /// Исторически сценарий упирался в конструктор <see cref="AiPlayer"/>
    /// (обязательная NeuralNetwork) и в обвязку GradeMain на plugin-пути.
    /// С введением границы <see cref="IGameParticipant"/> сценарий проходит
    /// через GameSession.PlayOneGame напрямую (см. ParticipantSelfPlayTests),
    /// минуя AiPlayer. Здесь закреплено, что прежний конструктор AiPlayer
    /// при этом НЕ изменился: сеть по-прежнему обязательна (путь GradeMain
    /// сохранён), а участнику без сети она и не нужна.
    /// </summary>
    [TestClass]
    public class NetworkFreePluginScenarioTests
    {
        // === Плагин сети не требует: выбор хода и собственное состояние ===

        [TestMethod]
        public void Plugin_Chooses_First_Free_Cell_Without_Network()
        {
            var plugin = new FirstFreeCellPlugin();
            var field = Playfield.From(new GameBoard(9, 5), CellState.Own);

            var move = plugin.ChooseMove(field);

            Assert.IsNotNull(move);
            Assert.AreEqual(0, move.Value.X, "Первый свободный ход — столбец 0");
            Assert.AreEqual(0, move.Value.Y, "Первый свободный ход — строка 0");

            // Детерминизм: повторный вызов на том же поле — тот же ход.
            var again = plugin.ChooseMove(field);
            Assert.AreEqual(move.Value, again!.Value);
        }

        [TestMethod]
        public void Plugin_Skips_Occupied_First_Cell_Without_Network()
        {
            var board = new GameBoard(9, 5);
            board[0, 0] = CellState.Own; // строка 0, столбец 0 занята

            var plugin = new FirstFreeCellPlugin();
            var move = plugin.ChooseMove(Playfield.From(board, CellState.Enemy));

            Assert.IsNotNull(move);
            Assert.AreEqual(1, move.Value.X, "Обход построчно: после (X=0,Y=0) идёт (X=1,Y=0)");
            Assert.AreEqual(0, move.Value.Y);
        }

        [TestMethod]
        public void Plugin_Owns_Training_State_Without_Network()
        {
            // Плагин самодостаточен: буфер и настройки — его собственные,
            // никакая сеть/GradeMain для их существования не нужны.
            var plugin = new FirstFreeCellPlugin();

            Assert.IsNotNull(plugin.CriticalBuffer);
            Assert.IsNotNull(plugin.TrainingSettings);
            Assert.AreSame(plugin.CriticalBuffer, plugin.TrainingSettings.Buffer);

            Assert.AreEqual(0, plugin.GamesLearned);
            Assert.AreEqual(0, plugin.RecordedMoves.Count);
        }

        // === Прежний конструктор AiPlayer не изменён (путь GradeMain сохранён) ===

        [TestMethod]
        public void AiPlayer_Constructor_Still_Requires_Network()
        {
            // Граница IGameParticipant НЕ ослабила AiPlayer: его конструктор
            // по-прежнему обязателен с NeuralNetwork (путь GradeMain не менялся).
            // Участник без сети подключается к партии НЕ через AiPlayer,
            // а через GamePluginParticipant (см. ParticipantSelfPlayTests).
            var ex = Assert.ThrowsException<ArgumentNullException>(
                () => new AiPlayer(null!));

            Assert.AreEqual("network", ex.ParamName,
                "AiPlayer по-прежнему требует NeuralNetwork");
        }
    }
}
