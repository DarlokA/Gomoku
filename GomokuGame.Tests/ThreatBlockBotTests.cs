using System.Collections.Generic;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Тесты правилового бота <see cref="ThreatBlockBot"/>: захват победы,
    /// блокировка угроз противника (открытая тройка, разрыв, немедленная победа),
    /// построение своих линий, детерминизм, контракт плагина без обучения
    /// и сквозная партия через движок против «первой свободной клетки».
    /// </summary>
    [TestClass]
    public class ThreatBlockBotTests
    {
        private static Playfield Field(
            int width, int height, int winLength,
            params (int X, int Y, PlayfieldCell Cell)[] stones)
        {
            var map = new Dictionary<(int, int), PlayfieldCell>();
            foreach (var (x, y, cell) in stones) map[(x, y)] = cell;

            return Playfield.Create(width, height, winLength,
                (x, y) => map.TryGetValue((x, y), out var c) ? c : PlayfieldCell.Empty);
        }

        private static bool IsMove(PluginMove? move, int x, int y) =>
            move.HasValue && move.Value.X == x && move.Value.Y == y;

        private static void AssertSameMove(PluginMove? a, PluginMove? b)
        {
            Assert.IsTrue(
                a.HasValue == b.HasValue &&
                (!a.HasValue || (a!.Value.X == b!.Value.X && a.Value.Y == b.Value.Y)),
                $"Ожидали тот же ход: {a}, получен: {b}");
        }

        [TestMethod]
        public void Bot_Takes_Immediate_Win()
        {
            // Свои: 4 в линию (3,4)–(6,4); победа в (2,4) или (7,4).
            var field = Field(9, 9, 5,
                (3, 4, PlayfieldCell.Own), (4, 4, PlayfieldCell.Own),
                (5, 4, PlayfieldCell.Own), (6, 4, PlayfieldCell.Own),
                (0, 0, PlayfieldCell.Enemy));

            var move = new ThreatBlockBot().ChooseMove(field);

            Assert.IsTrue(
                IsMove(move, 2, 4) || IsMove(move, 7, 4),
                $"Бот обязан взять немедленную победу, получен ход {move}");
        }

        [TestMethod]
        public void Bot_Blocks_Enemy_Immediate_Win()
        {
            // Противник: 4 в линию (3,4)–(6,4); его победные клетки (2,4) и (7,4).
            var field = Field(9, 9, 5,
                (3, 4, PlayfieldCell.Enemy), (4, 4, PlayfieldCell.Enemy),
                (5, 4, PlayfieldCell.Enemy), (6, 4, PlayfieldCell.Enemy),
                (0, 0, PlayfieldCell.Own), (1, 0, PlayfieldCell.Own));

            var move = new ThreatBlockBot().ChooseMove(field);

            Assert.IsTrue(
                IsMove(move, 2, 4) || IsMove(move, 7, 4),
                $"Бот обязан заблокировать победу противника, получен ход {move}");
        }

        [TestMethod]
        public void Bot_Prefers_Win_Over_Block()
        {
            // У обеих сторон по 4 в линию: бот обязан выиграть, а не блокировать.
            var field = Field(9, 9, 5,
                (3, 4, PlayfieldCell.Own), (4, 4, PlayfieldCell.Own),
                (5, 4, PlayfieldCell.Own), (6, 4, PlayfieldCell.Own),
                (3, 0, PlayfieldCell.Enemy), (4, 0, PlayfieldCell.Enemy),
                (5, 0, PlayfieldCell.Enemy), (6, 0, PlayfieldCell.Enemy));

            var move = new ThreatBlockBot().ChooseMove(field);

            Assert.IsTrue(
                IsMove(move, 2, 4) || IsMove(move, 7, 4),
                $"Победа важнее блокировки, получен ход {move}");
        }

        [TestMethod]
        public void Bot_Blocks_Open_Three()
        {
            // Открытая тройка противника (3,4)–(5,4): её обязаны закрыть у конца,
            // иначе противник получит открытую четвёрку.
            var field = Field(9, 9, 5,
                (3, 4, PlayfieldCell.Enemy), (4, 4, PlayfieldCell.Enemy),
                (5, 4, PlayfieldCell.Enemy),
                (0, 0, PlayfieldCell.Own), (1, 0, PlayfieldCell.Own));

            var move = new ThreatBlockBot().ChooseMove(field);

            Assert.IsTrue(
                IsMove(move, 2, 4) || IsMove(move, 6, 4),
                $"Открытая тройка закрывается у конца, получен ход {move}");
        }

        [TestMethod]
        public void Bot_Extends_Own_Open_Three()
        {
            // Своя открытая тройка (3,4)–(5,4): бот обязан продлить её до открытой четвёрки.
            var field = Field(9, 9, 5,
                (3, 4, PlayfieldCell.Own), (4, 4, PlayfieldCell.Own),
                (5, 4, PlayfieldCell.Own),
                (0, 0, PlayfieldCell.Enemy));

            var move = new ThreatBlockBot().ChooseMove(field);

            Assert.IsTrue(
                IsMove(move, 2, 4) || IsMove(move, 6, 4),
                $"Свою открытую тройку продлевают, получен ход {move}");
        }

        [TestMethod]
        public void Bot_Blocks_Gap_Threat()
        {
            // Противник X_XX: клетка-разрыв (5,4) замыкает линию из 5 — её обязаны взять.
            var field = Field(9, 9, 5,
                (3, 4, PlayfieldCell.Enemy), (4, 4, PlayfieldCell.Enemy),
                (6, 4, PlayfieldCell.Enemy), (7, 4, PlayfieldCell.Enemy),
                (0, 0, PlayfieldCell.Own));

            var move = new ThreatBlockBot().ChooseMove(field);

            Assert.IsTrue(IsMove(move, 5, 4),
                $"Угрозу с разрывом закрывают в разрыве, получен ход {move}");
        }

        [TestMethod]
        public void Empty_Board_Returns_Center()
        {
            var field = Field(9, 9, 5);

            var move = new ThreatBlockBot().ChooseMove(field);

            Assert.IsTrue(IsMove(move, 4, 4),
                $"Пустое поле — ход в центр, получен {move}");
        }

        [TestMethod]
        public void Full_Board_Returns_Null()
        {
            var stones = new List<(int, int, PlayfieldCell)>();
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 3; x++)
                    stones.Add((x, y, PlayfieldCell.Enemy));

            var move = new ThreatBlockBot().ChooseMove(Field(3, 3, 3, stones.ToArray()));

            Assert.IsNull(move, "На заполненном поле ходов нет — null");
        }

        [TestMethod]
        public void Bot_Is_Deterministic()
        {
            var field = Field(9, 9, 5,
                (3, 4, PlayfieldCell.Own), (4, 4, PlayfieldCell.Own),
                (5, 3, PlayfieldCell.Enemy), (0, 0, PlayfieldCell.Enemy));

            var bot = new ThreatBlockBot();
            var first = bot.ChooseMove(field);
            var second = bot.ChooseMove(field);
            var otherBot = new ThreatBlockBot().ChooseMove(field);

            AssertSameMove(first, second);
            AssertSameMove(first, otherBot);
        }

        [TestMethod]
        public void Plugin_Contract_No_Learning()
        {
            var bot = new ThreatBlockBot();

            Assert.AreEqual("ThreatBlockBot", bot.Name);
            Assert.IsNotNull(bot.CriticalBuffer, "Буфер обязан существовать (контракт)");
            Assert.IsNotNull(bot.TrainingSettings);
            Assert.AreSame(bot.CriticalBuffer, bot.TrainingSettings.Buffer);

            var transcript = new GameTranscript(9, 9, 5);
            transcript.Complete(CellState.Own);

            Assert.AreEqual(0.0, bot.LearnFromGame(transcript),
                "Бот не обучается — loss 0");
        }

        [TestMethod]
        public void Bot_Beats_FirstFreeCell_As_X()
        {
            var result = GameSession.PlayOneGame(
                new GamePluginParticipant(new ThreatBlockBot()),
                new GamePluginParticipant(new FirstFreeCellPlugin()),
                boardWidth: 9, boardHeight: 9, winLength: 5);

            Assert.AreEqual(CellState.Own, result.Winner,
                "Бот обязан обыграть «первую свободную клетку» за X");
        }

        [TestMethod]
        public void Bot_Beats_FirstFreeCell_As_O()
        {
            var result = GameSession.PlayOneGame(
                new GamePluginParticipant(new FirstFreeCellPlugin()),
                new GamePluginParticipant(new ThreatBlockBot()),
                boardWidth: 9, boardHeight: 9, winLength: 5);

            // Бот играет за O — в движке это CellState.Enemy.
            Assert.AreEqual(CellState.Enemy, result.Winner,
                "Бот обязан обыграть «первую свободную клетку» за O");
        }
    }
}