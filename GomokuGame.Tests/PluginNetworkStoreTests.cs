using GomokuGame.Services;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Список сетей плагина (PluginNetworkStore.GetNetworkNames) не должен
    /// содержать служебные файлы настроек плагина: settings.json (игровые)
    /// и training.json (обучение) — это не сети.
    /// </summary>
    [TestClass]
    public class PluginNetworkStoreTests
    {
        private static readonly string[] Reserved = { "settings", "training", "SETTINGS", "Training" };

        [TestMethod]
        public void ReservedFileNames_AreRecognized()
        {
            foreach (string name in Reserved)
                Assert.IsTrue(PluginNetworkStore.IsReservedFileName(name), name);

            Assert.IsFalse(PluginNetworkStore.IsReservedFileName("default"));
            Assert.IsFalse(PluginNetworkStore.IsReservedFileName("settings2"));
        }

        [TestMethod]
        public void GetNetworkNames_Excludes_SettingsFiles()
        {
            string plugin = "TestPlugin_" + Guid.NewGuid().ToString("N");
            string dir = PluginNetworkStore.PluginDirectory(plugin);
            try
            {
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "default.json"), "{}");
                File.WriteAllText(Path.Combine(dir, "net_b.json"), "{}");
                File.WriteAllText(Path.Combine(dir, PluginNetworkStore.SettingsFileName), "{}");
                File.WriteAllText(Path.Combine(dir, PluginNetworkStore.TrainingSettingsFileName), "{}");

                var names = PluginNetworkStore.GetNetworkNames(plugin);

                CollectionAssert.AreEqual(new[] { "default", "net_b" }, names.ToArray());
            }
            finally
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
        }
    }
}