using System.Text;
using System.Text.RegularExpressions;
using GomokuGame.Trainer;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Команда play тренера: парсер аргументов и протокол маркеров
    /// (<c>-- AWAIT_MOVE --</c> / <c>-- MOVE ... --</c> / <c>-- GAME_OVER ... --</c> /
    /// <c>-- SESSION_END ... --</c>), по которому LocalTrainAgent ведёт живую партию
    /// модели против сети.
    /// </summary>
    [TestClass]
    public class PlaySessionTests
    {
        private static Dictionary<string, string> Args(params string[] kv)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < kv.Length; i += 2) d[kv[i]] = kv[i + 1];
            return d;
        }

        /// <summary>Аргументы по умолчанию: console X против random O, 9x9, одна партия.</summary>
        private static PlayArguments Defaults() => new PlayArguments
        {
            Game = new GameSettings(9, 9, 5),
            Games = 1,
            FileX = "console",
            FileO = "random",
            Epsilon = 0.0,
        };

        private static string Run(PlayArguments args, string input)
        {
            var writer = new StringWriter();
            PlaySession.Run(args, new StringReader(input), writer);
            return writer.ToString();
        }

        private static int CountOccurrences(string text, string token)
        {
            int n = 0, i = 0;
            while ((i = text.IndexOf(token, i, StringComparison.Ordinal)) >= 0)
            {
                n++;
                i += token.Length;
            }
            return n;
        }

        // ==================== ПАРСЕР ====================

        [TestMethod]
        public void Parser_NoSides_DefaultsToConsoleX()
        {
            var a = PlayArgumentsParser.ParsePlayArguments(Args());
            Assert.AreEqual("console", a.FileX);
            Assert.AreEqual("network", a.FileO);
            Assert.AreEqual(1, a.Games);
            Assert.AreEqual(0.0, a.Epsilon);
            Assert.AreEqual(9, a.Game.BoardWidth);
            Assert.AreEqual(9, a.Game.BoardHeight);
            Assert.AreEqual(5, a.Game.WinLength);
        }

        [TestMethod]
        public void Parser_OnlyConsoleX_OtherIsNetwork()
        {
            var a = PlayArgumentsParser.ParsePlayArguments(Args("x", "console"));
            Assert.AreEqual("console", a.FileX);
            Assert.AreEqual("network", a.FileO);
        }

        [TestMethod]
        public void Parser_OnlyConsoleO_OtherIsNetwork()
        {
            var a = PlayArgumentsParser.ParsePlayArguments(Args("o", "console"));
            Assert.AreEqual("network", a.FileX);
            Assert.AreEqual("console", a.FileO);
        }

        [TestMethod]
        public void Parser_BothConsole_Throws()
            => Assert.ThrowsException<FormatException>(() =>
                PlayArgumentsParser.ParsePlayArguments(Args("x", "console", "o", "console")));

        [TestMethod]
        public void Parser_BothNetworks_Throws()
            => Assert.ThrowsException<FormatException>(() =>
                PlayArgumentsParser.ParsePlayArguments(Args("x", "net_a", "o", "net_b")));

        [TestMethod]
        public void Parser_GamesZero_Throws()
            => Assert.ThrowsException<FormatException>(() =>
                PlayArgumentsParser.ParsePlayArguments(Args("x", "console", "games", "0")));

        [TestMethod]
        public void Parser_EpsilonComma_AndBoardSize()
        {
            var a = PlayArgumentsParser.ParsePlayArguments(Args(
                "x", "console", "o", "net", "epsilon", "0,5",
                "width", "7", "height", "8", "win", "4", "games", "3"));
            Assert.AreEqual(0.5, a.Epsilon, 1e-9);
            Assert.AreEqual(7, a.Game.BoardWidth);
            Assert.AreEqual(8, a.Game.BoardHeight);
            Assert.AreEqual(4, a.Game.WinLength);
            Assert.AreEqual(3, a.Games);
        }

        // ==================== СЕССИЯ ====================

        [TestMethod]
        public void Session_EofImmediately_EndsWithZeroScore()
        {
            string outText = Run(Defaults(), "");

            StringAssert.Contains(outText, "=== GomokuGame Trainer / PLAY ===");
            StringAssert.Contains(outText, "-- GAME 1/1 --");

            // Доска напечатана до первого запроса хода.
            int board = outText.IndexOf("0 |", StringComparison.Ordinal);
            int await0 = outText.IndexOf("-- AWAIT_MOVE --", StringComparison.Ordinal);
            Assert.IsTrue(board >= 0 && await0 > board, "доска должна идти до AWAIT_MOVE");

            StringAssert.Contains(outText, "-- SESSION_END X=0 O=0 D=0 --");
            Assert.IsFalse(outText.Contains("-- GAME_OVER"), "партия не должна завершиться");
        }

        [TestMethod]
        public void Session_Quit_EndsWithZeroScore()
        {
            string outText = Run(Defaults(), "quit" + Environment.NewLine);
            StringAssert.Contains(outText, "-- SESSION_END X=0 O=0 D=0 --");
            Assert.IsFalse(outText.Contains("-- GAME_OVER"));
        }

        [TestMethod]
        public void Session_InvalidInput_PromptsAgain()
        {
            string outText = Run(Defaults(),
                "abc" + Environment.NewLine +
                "99 99" + Environment.NewLine +
                "quit" + Environment.NewLine);

            StringAssert.Contains(outText, "!! Expected two numbers");
            StringAssert.Contains(outText, "!! Illegal move (99,99)");

            // Три чтения (abc, 99 99, quit) → три запроса хода.
            Assert.AreEqual(3, CountOccurrences(outText, "-- AWAIT_MOVE --"));
            StringAssert.Contains(outText, "-- SESSION_END X=0 O=0 D=0 --");
        }

        [TestMethod]
        public void Session_Markers_StructureIsConsistent()
        {
            var args = Defaults();
            args.Game = new GameSettings(5, 5, 5);

            var moves = new StringBuilder();
            for (int r = 0; r < 5; r++)
                for (int c = 0; c < 5; c++)
                    moves.Append(r).Append(' ').Append(c).Append(Environment.NewLine);

            string outText = Run(args, moves.ToString());

            // Первый запрос хода идти раньше первого хода X.
            int await0 = outText.IndexOf("-- AWAIT_MOVE --", StringComparison.Ordinal);
            int moveX = outText.IndexOf("-- MOVE X ", StringComparison.Ordinal);
            Assert.IsTrue(await0 >= 0 && moveX > await0,
                "первый AWAIT_MOVE должен идти раньше первого MOVE X");

            // SESSION_END — последний маркер, ничего после него.
            int sessionEnd = outText.IndexOf("-- SESSION_END ", StringComparison.Ordinal);
            Assert.IsTrue(sessionEnd >= 0);
            Assert.AreEqual(sessionEnd, outText.LastIndexOf("-- SESSION_END ", StringComparison.Ordinal),
                "SESSION_END должен быть ровно один");

            // Последняя строка — SESSION_END с валидным счётом.
            string[] lines = outText.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            string lastLine = lines[^1];
            var m = Regex.Match(lastLine, @"^-- SESSION_END X=(\d+) O=(\d+) D=(\d+) --$");
            Assert.IsTrue(m.Success, $"последняя строка: {lastLine}");
            int sum = int.Parse(m.Groups[1].Value) + int.Parse(m.Groups[2].Value) +
                      int.Parse(m.Groups[3].Value);

            int gameOver = outText.IndexOf("-- GAME_OVER ", StringComparison.Ordinal);
            if (gameOver >= 0)
            {
                // Партия доиграна: GAME_OVER есть, до SESSION_END нет ни ходов, ни запросов.
                Assert.IsTrue(gameOver < sessionEnd);
                Assert.AreEqual(1, sum, "доигранная партия даёт счёт 1");
                string tail = outText.Substring(gameOver);
                Assert.IsFalse(tail.Contains("-- AWAIT_MOVE --"));
                Assert.IsFalse(tail.Contains("-- MOVE "));
            }
            else
            {
                // Ввод исчерпан до конца партии — серия прервана, счёт 0:0:0.
                Assert.AreEqual(0, sum);
                StringAssert.Contains(outText, "-- SESSION_END X=0 O=0 D=0 --");
            }
        }
    }
}
