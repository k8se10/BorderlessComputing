// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Text.Json.Nodes;

using Microsoft.VisualStudio.TestTools.UnitTesting;
using MouseWithoutBorders.Class;

namespace BorderlessComputing.Tests;

[TestClass]
public class MwbImportTests
{
    private const string PowerToys = """
        {"properties":{"SecurityKey":{"value":"mwb-dpapi:v1:sample"},"UseService":{"value":true},"ShowOriginalUI":{"value":true},"FirstRun":{"value":true},
        "WrapMouse":{"value":false},"MachineMatrixString":["DESK","LAPTOP","",""],"Name2IP":{"value":"LAPTOP 10.0.0.2"}},"name":"MouseWithoutBorders","version":"1.1"}
        """;

    private string folder = string.Empty;

    [TestInitialize]
    public void CreateFolder() => folder = Directory.CreateTempSubdirectory("bc-import-").FullName;

    [TestCleanup]
    public void DeleteFolder() => Directory.Delete(folder, recursive: true);

    private void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [TestMethod]
    public void TakesTheKeyLayoutAndOptions()
    {
        Write(MwbImport.PowerToysFile(folder), PowerToys);
        Assert.IsTrue(MwbImport.Run(folder));
        JsonNode p = JsonNode.Parse(File.ReadAllText(MwbImport.OurFile(folder)))!["properties"]!;
        Assert.AreEqual("mwb-dpapi:v1:sample", (string)p["SecurityKey"]!["value"]);
        Assert.AreEqual("LAPTOP", (string)p["MachineMatrixString"]![1]);
        Assert.IsFalse((bool)p["WrapMouse"]!["value"]!);
        Assert.IsNull(p["UseService"]);
        Assert.IsNull(p["FirstRun"]);
        Assert.AreEqual(PowerToys, File.ReadAllText(MwbImport.PowerToysFile(folder)));
        Assert.AreEqual(1, Directory.GetFiles(Path.GetDirectoryName(MwbImport.OurFile(folder))!).Length);
    }

    [TestMethod]
    public void NeverReplacesOurOwnSettings()
    {
        Write(MwbImport.PowerToysFile(folder), PowerToys);
        Write(MwbImport.OurFile(folder), "ours");
        Assert.IsFalse(MwbImport.Run(folder));
        Assert.AreEqual("ours", File.ReadAllText(MwbImport.OurFile(folder)));
    }

    [TestMethod]
    [DataRow("not json")]
    [DataRow("[]")]
    [DataRow("{\"properties\":{}}")]
    [DataRow("{\"properties\":{\"SecurityKey\":{\"value\":\"\"}}}")]
    public void IgnoresFilesWithoutAKey(string text)
    {
        Write(MwbImport.PowerToysFile(folder), text);
        Assert.IsFalse(MwbImport.Run(folder));
        Assert.IsFalse(File.Exists(MwbImport.OurFile(folder)));
    }

    [TestMethod]
    public void NothingToImport() => Assert.IsFalse(MwbImport.Run(folder));
}
