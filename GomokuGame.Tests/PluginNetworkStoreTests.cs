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

        [TestMethod]
        public void PluginName_RejectsTraversalAndReservedNames()
        {
            foreach (string name in new[] { "../Escape", @"..\Escape", "CON", "default.", "plugin*" })
            {
                Assert.ThrowsException<ArgumentException>(
                    () => PluginNetworkStore.PluginDirectory(name),
                    name);
            }

            string validPluginDirectory = PluginNetworkStore.PluginDirectory("ThreatBlockBot");
            Assert.IsTrue(validPluginDirectory.EndsWith("ThreatBlockBot"));
        }

        [TestMethod]
        public void NetworkName_RejectsTraversalReservedAndLongNames()
        {
            foreach (string name in new[] { "../net", @"..\net", "NUL", "settings", "training", "net/name", "net*" })
            {
                Assert.ThrowsException<ArgumentException>(
                    () => PluginNetworkStore.NetworkPath("TestPlugin", name),
                    name);
            }

            Assert.ThrowsException<ArgumentException>(
                () => PluginNetworkStore.NetworkPath("TestPlugin", new string('n', 129)));
            string validNetworkPath = PluginNetworkStore.NetworkPath("TestPlugin", "network_v1");
            Assert.IsTrue(validNetworkPath.EndsWith("network_v1.json"));
        }

        [TestMethod]
        public void TryFindNetworkInPlugins_FindsNetworkInPluginFolder()
        {
            string plugin = "TestPlugin_" + Guid.NewGuid().ToString("N");
            string networkName = "net_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string dir = PluginNetworkStore.PluginDirectory(plugin);
            try
            {
                Directory.CreateDirectory(dir);
                string networkPath = Path.Combine(dir, networkName + ".json");
                File.WriteAllText(networkPath, "{}");

                string? found = GomokuGame.Trainer.PathHelper.TryFindNetworkInPlugins(networkName);

                Assert.IsNotNull(found, "сеть в папке плагина должна находиться");
                Assert.AreEqual(Path.GetFullPath(networkPath), Path.GetFullPath(found!));
            }
            finally
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
        }

        [TestMethod]
        public void TryFindNetworkInPlugins_MissingAndReservedReturnNull()
        {
            // Сеть, которой нет ни в корне, ни в папках плагинов → null.
            Assert.IsNull(GomokuGame.Trainer.PathHelper.TryFindNetworkInPlugins(
                "no_such_network_" + Guid.NewGuid().ToString("N")));

            // Служебные имена и мусорные имена не считаются сетями.
            Assert.IsNull(GomokuGame.Trainer.PathHelper.TryFindNetworkInPlugins("settings"));
            Assert.IsNull(GomokuGame.Trainer.PathHelper.TryFindNetworkInPlugins("training"));
            Assert.IsNull(GomokuGame.Trainer.PathHelper.TryFindNetworkInPlugins("../net"));
        }
    }
}