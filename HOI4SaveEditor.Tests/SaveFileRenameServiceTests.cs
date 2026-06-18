using HOI4SaveEditor.Core;

namespace HOI4SaveEditor.Tests;

[TestClass]
public sealed class SaveFileRenameServiceTests
{
    private readonly SaveFileRenameService _service = new();

    [TestMethod]
    public void RenameFolder_RenamesSaveAndNormalizesTitle()
    {
        var directory = CreateTempDirectory();

        try
        {
            WriteSave(directory, "перед   вторжением в   турцию.hoi4", """
                date="1937.12.11.4"
                player="SOV"
                """);

            var result = _service.RenameFolder(directory, ResolveCountryLabel);

            var expectedPath = Path.Combine(directory, "СССР.1937.Декабрь.11.Перед вторжением в турцию.hoi4");
            Assert.IsTrue(File.Exists(expectedPath));
            Assert.AreEqual("Переименован", result.Items.Single().Status);
            Assert.AreEqual("СССР.1937.Декабрь.11.Перед вторжением в турцию.hoi4", result.Items.Single().TargetFileName);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void PreviewFolder_DoesNotRenameSaveButReportsTargetName()
    {
        var directory = CreateTempDirectory();

        try
        {
            WriteSave(directory, "перед вторжением.hoi4", """
                date="1937.12.11.4"
                player="SOV"
                """);

            var result = _service.PreviewFolder(directory, ResolveCountryLabel);

            Assert.IsTrue(File.Exists(Path.Combine(directory, "перед вторжением.hoi4")));
            Assert.IsFalse(File.Exists(Path.Combine(directory, "СССР.1937.Декабрь.11.Перед вторжением.hoi4")));
            Assert.AreEqual("Готово", result.Items.Single().Status);
            Assert.AreEqual("СССР.1937.Декабрь.11.Перед вторжением.hoi4", result.Items.Single().TargetFileName);
            StringAssert.Contains(result.Summary, "к переименованию 1");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void RenameFolder_UsesPlayerCountriesBlockWhenPlayerFieldMissing()
    {
        var directory = CreateTempDirectory();

        try
        {
            WriteSave(directory, "научный прорыв.hoi4", """
                date="1945.10.5.12"
                player_countries={
                    GER={
                        user="Tester"
                    }
                }
                """);

            _service.RenameFolder(directory, ResolveCountryLabel);

            var expectedPath = Path.Combine(directory, "Германия.1945.Октябрь.5.Научный прорыв.hoi4");
            Assert.IsTrue(File.Exists(expectedPath));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void RenameFolder_StripsNestedManualPrefixForCurrentCountryAndDate()
    {
        var directory = CreateTempDirectory();

        try
        {
            WriteSave(directory, "СССР.1937.Июнь.15.СССР.1937.Июнь.Румыния капитулирует.hoi4", """
                date="1937.6.15.6"
                player="SOV"
                """);

            _service.RenameFolder(directory, ResolveCountryLabel);

            var expectedPath = Path.Combine(directory, "СССР.1937.Июнь.15.Румыния капитулирует.hoi4");
            Assert.IsTrue(File.Exists(expectedPath));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void RenameFolder_StripsNestedManualMonthPrefixWithoutDay()
    {
        var directory = CreateTempDirectory();

        try
        {
            WriteSave(directory, "СССР.1937.Апрель.10.СССР.1937.Апрель.Перед вторжением в Турцию и Румынию.hoi4", """
                date="1937.4.10.8"
                player="SOV"
                """);

            _service.RenameFolder(directory, ResolveCountryLabel);

            var expectedPath = Path.Combine(directory, "СССР.1937.Апрель.10.Перед вторжением в Турцию и Румынию.hoi4");
            Assert.IsTrue(File.Exists(expectedPath));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void RenameFolder_StripsLeadingCountryDuplicateFromTitle()
    {
        var directory = CreateTempDirectory();

        try
        {
            WriteSave(directory, "СССР.1937.Сентябрь.12.СССР.Агентство - 3 дня до окончания операции - 5.Колумбия.hoi4", """
                date="1937.9.12.8"
                player="SOV"
                """);

            _service.RenameFolder(directory, ResolveCountryLabel);

            var expectedPath = Path.Combine(directory, "СССР.1937.Сентябрь.12.Агентство - 3 дня до окончания операции - 5.Колумбия.hoi4");
            Assert.IsTrue(File.Exists(expectedPath));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void RenameFolder_StripsRepeatedCountryYearMonthPrefix()
    {
        var directory = CreateTempDirectory();

        try
        {
            WriteSave(directory, "СССР.1937.Сентябрь.2.СССР.1937.Сентябрь.Оперативники и ученые обучены.hoi4", """
                date="1937.9.2.8"
                player="SOV"
                """);

            _service.RenameFolder(directory, ResolveCountryLabel);

            var expectedPath = Path.Combine(directory, "СССР.1937.Сентябрь.2.Оперативники и ученые обучены.hoi4");
            Assert.IsTrue(File.Exists(expectedPath));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void RenameFolder_StripsLegacyPrefixAndAvoidsCollisions()
    {
        var directory = CreateTempDirectory();

        try
        {
            const string saveContent = """
                date="1937.9.28.20"
                player="SOV"
                """;

            WriteSave(directory, "SOV_1937_09_28_20_temp.edited.hoi4", saveContent);
            WriteSave(directory, "temp.edited.hoi4", saveContent);

            var result = _service.RenameFolder(directory, ResolveCountryLabel);

            var primaryPath = Path.Combine(directory, "СССР.1937.Сентябрь.28.Temp.edited.hoi4");
            var collisionPath = Path.Combine(directory, "СССР.1937.Сентябрь.28.Temp.edited (2).hoi4");

            Assert.IsTrue(File.Exists(primaryPath));
            Assert.IsTrue(File.Exists(collisionPath));
            Assert.AreEqual(2, result.Items.Count(item => item.Status == "Переименован"));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void RenameFolder_SkipsSaveWithoutGameDate()
    {
        var directory = CreateTempDirectory();

        try
        {
            WriteSave(directory, "без даты.hoi4", """
                player="SOV"
                """);

            var result = _service.RenameFolder(directory, ResolveCountryLabel);

            Assert.IsTrue(File.Exists(Path.Combine(directory, "без даты.hoi4")));
            Assert.AreEqual("Пропущен", result.Items.Single().Status);
            StringAssert.Contains(result.Summary, "пропущено 1");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static string ResolveCountryLabel(string? tag) => tag switch
    {
        "SOV" => "СССР",
        "GER" => "Германия",
        _ => tag ?? "Неизвестная страна"
    };

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"hoi4-save-rename-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void WriteSave(string directory, string fileName, string content) =>
        File.WriteAllText(Path.Combine(directory, fileName), content);
}
