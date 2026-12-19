using System.Text.Json;
using GomokuGame.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Настройки ботов XBot/OBot в settings.json.
    ///
    /// Регресс: XBot/OBot были get-only свойствами, и System.Text.Json
    /// пропускал их при десериализации — выбранные плагины терялись при
    /// загрузке (в UI партия стартовала с «Плагин не выбран»).
    /// </summary>
    [TestClass]
    public class BotSettingsSerializationTests
    {
        [TestMethod]
        public void XBot_And_OBot_RoundTrip_Through_Json()
        {
            var source = new GameSettings();
            source.XBot.PluginName = "ThreatBlockBot";
            source.XBot.NetworkName = "";
            source.OBot.PluginName = "DiscountedWithShaping";
            source.OBot.NetworkName = "default";
            source.XIsComputer = true;
            source.OIsComputer = true;

            var json = JsonSerializer.Serialize(source);

            var loaded = JsonSerializer.Deserialize<GameSettings>(json)!;

            Assert.AreEqual("ThreatBlockBot", loaded.XBot.PluginName,
                "Плагин X должен переживать сериализацию");
            Assert.AreEqual("", loaded.XBot.NetworkName);
            Assert.AreEqual("DiscountedWithShaping", loaded.OBot.PluginName,
                "Плагин O должен переживать сериализацию");
            Assert.AreEqual("default", loaded.OBot.NetworkName);
        }

        [TestMethod]
        public void Missing_Bot_Objects_In_Json_Leave_Empty_Defaults()
        {
            var json = "{\"BoardWidth\":15,\"BoardHeight\":15,\"WinLength\":5}";

            var loaded = JsonSerializer.Deserialize<GameSettings>(json)!;

            Assert.IsNotNull(loaded.XBot, "XBot не должен быть null");
            Assert.IsNotNull(loaded.OBot, "OBot не должен быть null");
            Assert.AreEqual("", loaded.XBot.PluginName);
            Assert.AreEqual("", loaded.OBot.PluginName);
        }

        [TestMethod]
        public void Changing_Bot_Name_Raises_PropertyChanged_For_Side()
        {
            var settings = new GameSettings();
            var raised = new List<string>();
            settings.PropertyChanged += (_, e) => raised.Add(e.PropertyName ?? "");

            settings.XBot.PluginName = "ThreatBlockBot";
            settings.OBot.NetworkName = "default";

            CollectionAssert.Contains(raised, nameof(GameSettings.XBot));
            CollectionAssert.Contains(raised, nameof(GameSettings.OBot));
        }
    }
}