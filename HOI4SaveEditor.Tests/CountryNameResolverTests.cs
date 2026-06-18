using HOI4SaveEditor.Core;

namespace HOI4SaveEditor.Tests;

[TestClass]
public sealed class CountryNameResolverTests
{
    private readonly Hoi4SaveGameService _service = new();

    [TestMethod]
    public void ResolveCountryName_UsesIdeologyCosmeticAndOriginalTagFallbacks()
    {
        var localizations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SOV"] = "Россия",
            ["SOV_communism"] = "Советский Союз",
            ["URG"] = "Уругвай",
            ["URG_is_unaligned_URG_but_has_normal_URG_flag"] = "$URG$",
            ["SPR"] = "Испания",
            ["SPR_democratic"] = "Республика Испания"
        };

        var sov = new CountrySave("SOV", string.Empty, [], [], [], [], "communism", null, null, null, null);
        var urg = new CountrySave(
            "URG",
            string.Empty,
            [],
            [],
            [],
            [],
            "neutrality",
            "URG_is_unaligned_URG_but_has_normal_URG_flag",
            null,
            null,
            null);
        var dynamicSpain = new CountrySave("D01", string.Empty, [], [], [], [], "democratic", null, null, null, "SPR");

        Assert.AreEqual("Советский Союз", CountryNameResolver.ResolveCountryName(sov, localizations));
        Assert.AreEqual("Уругвай", CountryNameResolver.ResolveCountryName(urg, localizations));
        Assert.AreEqual("Республика Испания", CountryNameResolver.ResolveCountryName(dynamicSpain, localizations));
    }

    [TestMethod]
    public void ResolveCountryName_ExpandsOverlordAdjectiveInSubjectNames()
    {
        var localizations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SOV_autonomy_colony"] = "$OVERLORDADJ$ая Россия",
            ["ENG_ADJ"] = "британск"
        };

        var subject = new CountrySave(
            "SOV",
            string.Empty,
            [],
            [],
            [],
            [],
            null,
            null,
            "autonomy_colony",
            "ENG",
            null);

        Assert.AreEqual("британская Россия", CountryNameResolver.ResolveCountryName(subject, localizations));
    }

    [TestMethod]
    public void Load_ParsesCountryIdentityFieldsAndIgnoresBlocksOutsideCountries()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.hoi4");
        File.WriteAllText(
            path,
            """
            character_manager={
            	historical={
            	}
            }
            countries={
            	D01={
            		original_tag="SPR"
            		overlord="SOV"
            		autonomy_state="autonomy_puppet"
            		cosmetic_tag=""
            		politics={
            			ruling_party=communism
            		}
            		intelligence_agency={
            			name="Тест"
            			operative={
            				id={ id=5 type=4713 }
            				name="D01_test_agent"
            				skill=2
            				state="available_for_assignment"
            				traits={
            					operative_commando
            				}
            			}
            		}
            	}
            }
            unrelated_root={
            	D02={
            		intelligence_agency={
            			operative={
            				id={ id=6 type=4713 }
            				name="D02_should_not_be_loaded"
            				skill=1
            				state="available_for_assignment"
            				traits={
            					operative_seducer
            				}
            			}
            		}
            	}
            }
            """);

        try
        {
            var save = _service.Load(path);
            var country = save.Countries.Single();

            Assert.AreEqual("D01", country.Tag);
            Assert.AreEqual("SPR", country.OriginalTag);
            Assert.AreEqual("SOV", country.OverlordTag);
            Assert.AreEqual("autonomy_puppet", country.AutonomyState);
            Assert.AreEqual("communism", country.RulingPartyKey);
            Assert.HasCount(1, country.Operatives);
            Assert.AreEqual("D01_test_agent", country.Operatives.Single().RawName);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
