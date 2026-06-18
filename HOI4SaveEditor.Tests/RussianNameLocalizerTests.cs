using HOI4SaveEditor.Core;

namespace HOI4SaveEditor.Tests;

[TestClass]
public sealed class RussianNameLocalizerTests
{
    [TestMethod]
    public void Russify_ConvertsKnownLatinNamesToRussian()
    {
        Assert.AreEqual("Александр Радо", RussianNameLocalizer.Russify("SOV_alexander_rado"));
        Assert.AreEqual("Хорен Кузьма", RussianNameLocalizer.Russify("Khoren Kuzma"));
        Assert.AreEqual("Абрам Иоффе", RussianNameLocalizer.Russify("Abram Ioffe"));
    }

    [TestMethod]
    public void Russify_LeavesCyrillicNamesReadable()
    {
        Assert.AreEqual("Александр Радо", RussianNameLocalizer.Russify("Александр Радо"));
    }
}
