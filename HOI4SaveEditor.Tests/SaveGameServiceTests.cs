using HOI4SaveEditor.Core;

namespace HOI4SaveEditor.Tests;

[TestClass]
public sealed class SaveGameServiceTests
{
    private readonly Hoi4SaveGameService _service = new();

    [TestMethod]
    public void Load_ParsesOperativesScientistsAndPrograms()
    {
        var path = WriteTempSave();

        try
        {
            var save = _service.Load(path);
            var country = save.Countries.Single();

            Assert.AreEqual("SOV", save.PlayerCountryTag);
            Assert.AreEqual(3, save.GetFactionId("SOV"));
            Assert.AreEqual(3, save.GetFactionId("MON"));
            Assert.AreEqual("SOV", country.Tag);
            Assert.AreEqual("communism", country.RulingPartyKey);
            Assert.AreEqual(string.Empty, country.CosmeticTag);
            Assert.HasCount(4, save.IntelligenceAdvisors);
            Assert.HasCount(3, country.Operatives);
            Assert.HasCount(3, country.Scientists);
            Assert.HasCount(2, country.ResearchPrograms);
            Assert.HasCount(4, country.AllianceIntelligenceSlots);
            Assert.AreEqual("MON", save.ScientistDirectory[103].CountryTag);

            var activeOperative = country.Operatives.Single(item => item.RawName == "SOV_alexander_rado");
            Assert.AreEqual("SOV_alexander_rado", activeOperative.RawName);
            Assert.AreEqual(2, activeOperative.Skill);
            Assert.IsTrue(activeOperative.CanEditSkill);
            CollectionAssert.AreEquivalent(new[] { "operative_commando" }, activeOperative.CurrentTraits.ToArray());
            CollectionAssert.AreEqual(new[] { "SOV", "HUN" }, activeOperative.CurrentNationalities.ToArray());
            Assert.AreEqual("GFX_portrait_alexander_rado", activeOperative.CurrentPortraitKey);

            var recruitableOperative = country.Operatives.Single(item => item.RawName == "SOV_recruitable_agent");
            CollectionAssert.AreEquivalent(new[] { "operative_seducer" }, recruitableOperative.CurrentTraits.ToArray());
            CollectionAssert.AreEqual(new[] { "SOV" }, recruitableOperative.CurrentNationalities.ToArray());

            var noTraitOperative = country.Operatives.Single(item => item.RawName == "Khoren Kuzma");
            Assert.IsEmpty(noTraitOperative.CurrentTraits);
            Assert.IsTrue(noTraitOperative.CanEditTraits);

            var activeScientist = country.Scientists.Single(item => item.Token == "SOV_igor_kurchatov");
            Assert.AreEqual("SOV_igor_kurchatov", activeScientist.Token);
            Assert.IsTrue(
                activeScientist.Source.HasFlag(ScientistRosterSource.ActiveRoster),
                string.Join(" | ", country.Scientists.Select(item => $"{item.Token}:{item.Source}")));
            Assert.HasCount(1, activeScientist.Assignments);
            Assert.AreEqual(3, activeScientist.Specializations["specialization_nuclear"]);
            Assert.AreEqual("GFX_portrait_generic_europe_male_01", activeScientist.CurrentPortraitKey);

            var recruitScientist = country.Scientists.Single(item => item.Token == "SOV_future_scientist");
            Assert.IsTrue(recruitScientist.Source.HasFlag(ScientistRosterSource.RecruitmentPool));
            Assert.HasCount(1, recruitScientist.Assignments);
            CollectionAssert.AreEquivalent(new[] { "scientist_trait_fast_learner" }, recruitScientist.CurrentTraits.ToArray());

            var noTraitScientist = country.Scientists.Single(item => item.Token == "SOV_derenik_azarov");
            Assert.AreEqual(1, noTraitScientist.Specializations["specialization_land"]);
            Assert.IsEmpty(noTraitScientist.CurrentTraits);
            Assert.IsTrue(noTraitScientist.CanEditTraits);

            var program = country.ResearchPrograms.Single(item => item.Id == 20);
            CollectionAssert.AreEqual(new[] { 102, 103, 104 }, program.SupportScientistCharacterIds.ToArray());

            var allianceSlot = country.AllianceIntelligenceSlots.Single(item => item.SlotIndex == 1);
            Assert.AreEqual("Начальник оперативного штаба", allianceSlot.SlotName);
            Assert.AreEqual("SOV_vsevolod_merkulov", allianceSlot.CurrentAdvisorKey);
            Assert.IsTrue(save.IntelligenceAdvisors.Any(item => item.AdvisorKey == "GER_wilhelm_canaris"));
            Assert.IsTrue(save.IntelligenceAdvisors.Any(item => item.AdvisorKey == "POL_marian_rejewski"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void Save_PersistsEditedOperativeAndScientistTraits()
    {
        var path = WriteTempSave();
        var outputPath = Path.Combine(Path.GetDirectoryName(path)!, "edited-" + Path.GetFileName(path));

        try
        {
            var save = _service.Load(path);
            var operative = save.AllOperatives.Single(item => item.RawName == "SOV_alexander_rado");
            var scientist = save.AllScientists.Single(item => item.Token == "SOV_igor_kurchatov");

            operative.SetTraits(["operative_escape_artist", "operative_commando"]);
            operative.SetNationalities(["SOV", "VEN", "GER"]);
            operative.SetSkill(1);
            operative.SetPortraitKey("GFX_portrait_richard_sorge");
            scientist.SetTraits(["scientist_trait_nuclear_power_expert", "scientist_trait_genius"]);
            scientist.SetPortraitKey("GFX_portrait_generic_europe_male_13");

            _service.Save(save, outputPath);

            var reloaded = _service.Load(outputPath);
            var reloadedOperative = reloaded.AllOperatives.Single(item => item.RawName == "SOV_alexander_rado");
            var reloadedScientist = reloaded.AllScientists.Single(item => item.Token == "SOV_igor_kurchatov");

            CollectionAssert.AreEqual(
                new[] { "operative_escape_artist", "operative_commando" },
                reloadedOperative.CurrentTraits.ToArray());
            CollectionAssert.AreEqual(
                new[] { "SOV", "VEN", "GER" },
                reloadedOperative.CurrentNationalities.ToArray());
            Assert.AreEqual(1, reloadedOperative.Skill);
            CollectionAssert.AreEqual(
                new[] { "scientist_trait_nuclear_power_expert", "scientist_trait_genius" },
                reloadedScientist.CurrentTraits.ToArray());
            Assert.AreEqual("GFX_portrait_richard_sorge", reloadedOperative.CurrentPortraitKey);
            Assert.AreEqual("GFX_portrait_generic_europe_male_13", reloadedScientist.CurrentPortraitKey);
        }
        finally
        {
            File.Delete(path);
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
    }

    [TestMethod]
    public void Save_PersistsRenamedOperativeAndScientist()
    {
        var path = WriteTempSave();
        var outputPath = Path.Combine(Path.GetDirectoryName(path)!, "renamed-" + Path.GetFileName(path));

        try
        {
            var save = _service.Load(path);
            var operative = save.AllOperatives.Single(item => item.Id == 1);
            var scientist = save.AllScientists.Single(item => item.Token == "SOV_igor_kurchatov");

            operative.SetRawName("Александр Радо");
            scientist.SetRawName("Игорь Курчатов");

            _service.Save(save, outputPath);

            var savedText = File.ReadAllText(outputPath);
            StringAssert.Contains(savedText, "name=\"Александр Радо\"");
            StringAssert.Contains(savedText, "name=\"Игорь Курчатов\"");

            var reloaded = _service.Load(outputPath);
            var reloadedOperative = reloaded.AllOperatives.Single(item => item.Id == 1);
            var reloadedScientist = reloaded.AllScientists.Single(item => item.Token == "SOV_igor_kurchatov");

            Assert.AreEqual("Александр Радо", reloadedOperative.RawName);
            Assert.AreEqual("GFX_portrait_alexander_rado", reloadedOperative.CurrentPortraitKey);
            Assert.AreEqual("Игорь Курчатов", reloadedScientist.RawName);
        }
        finally
        {
            File.Delete(path);
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
    }

    [TestMethod]
    public void Save_InsertsScientistTraitBlock_WhenMissingInSource()
    {
        var path = WriteTempSave();
        var outputPath = Path.Combine(Path.GetDirectoryName(path)!, "scientist-traits-" + Path.GetFileName(path));

        try
        {
            var save = _service.Load(path);
            var scientist = save.AllScientists.Single(item => item.Token == "SOV_derenik_azarov");

            scientist.SetTraits(["scientist_trait_gifted_engineer", "scientist_trait_bright"]);

            _service.Save(save, outputPath);

            var savedText = File.ReadAllText(outputPath);
            StringAssert.Contains(savedText, "traits={");
            StringAssert.Contains(savedText, "\"scientist_trait_bright\"");
            StringAssert.Contains(savedText, "\"scientist_trait_gifted_engineer\"");
            StringAssert.Contains(savedText, "skills={");

            var reloaded = _service.Load(outputPath);
            var reloadedScientist = reloaded.AllScientists.Single(item => item.Token == "SOV_derenik_azarov");
            CollectionAssert.AreEqual(
                new[] { "scientist_trait_gifted_engineer", "scientist_trait_bright" },
                reloadedScientist.CurrentTraits.ToArray());
        }
        finally
        {
            File.Delete(path);
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
    }

    [TestMethod]
    public void Save_InsertsOperativeTraitBlock_WhenMissingInSource()
    {
        var path = WriteTempSave();
        var outputPath = Path.Combine(Path.GetDirectoryName(path)!, "operative-traits-" + Path.GetFileName(path));

        try
        {
            var save = _service.Load(path);
            var operative = save.AllOperatives.Single(item => item.RawName == "Khoren Kuzma");

            operative.SetTraits(["operative_linguist", "operative_commando"]);
            operative.SetNationalities(["SOV", "ARM"]);
            operative.SetSkill(2);

            _service.Save(save, outputPath);

            var savedText = File.ReadAllText(outputPath);
            StringAssert.Contains(savedText, "name=\"Khoren Kuzma\"");
            StringAssert.Contains(savedText, "traits={");
            StringAssert.Contains(savedText, "nationalities={");
            StringAssert.Contains(savedText, "operative_linguist");
            StringAssert.Contains(savedText, "operative_commando");
            StringAssert.Contains(savedText, "ARM");
            StringAssert.Contains(savedText, "skill=2");
            StringAssert.Contains(savedText, "in_progress={");

            var reloaded = _service.Load(outputPath);
            var reloadedOperative = reloaded.AllOperatives.Single(item => item.RawName == "Khoren Kuzma");
            CollectionAssert.AreEqual(
                new[] { "operative_linguist", "operative_commando" },
                reloadedOperative.CurrentTraits.ToArray());
            CollectionAssert.AreEqual(
                new[] { "SOV", "ARM" },
                reloadedOperative.CurrentNationalities.ToArray());
            Assert.AreEqual(2, reloadedOperative.Skill);
        }
        finally
        {
            File.Delete(path);
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
    }

    [TestMethod]
    public void Save_PersistsResearchProgramOrder()
    {
        var path = WriteTempSave();
        var outputPath = Path.Combine(Path.GetDirectoryName(path)!, "reordered-" + Path.GetFileName(path));

        try
        {
            var save = _service.Load(path);
            var country = save.Countries.Single();
            country.MoveResearchProgram(0, 1);

            _service.Save(save, outputPath);

            var reloaded = _service.Load(outputPath);
            CollectionAssert.AreEqual(
                new[] { 21, 20 },
                reloaded.Countries.Single().ResearchPrograms.Select(item => item.Id).ToArray());
        }
        finally
        {
            File.Delete(path);
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
    }

    [TestMethod]
    public void Save_PersistsOperativeOrder()
    {
        var path = WriteTempSave();
        var outputPath = Path.Combine(Path.GetDirectoryName(path)!, "operative-order-" + Path.GetFileName(path));

        try
        {
            var save = _service.Load(path);
            var country = save.Countries.Single();
            var activeOperatives = country.Operatives
                .Where(item => item.Source == OperativeRosterSource.ActiveAgency)
                .ToArray();

            CollectionAssert.AreEqual(new[] { 1, 3 }, activeOperatives.Select(item => item.Id).ToArray());

            country.MoveOperative(OperativeRosterSource.ActiveAgency, 0, 1);
            country.Operatives.Single(item => item.Id == 1).SetSkill(1);

            _service.Save(save, outputPath);

            var reloaded = _service.Load(outputPath);
            var reloadedActiveOperatives = reloaded.Countries.Single().Operatives
                .Where(item => item.Source == OperativeRosterSource.ActiveAgency)
                .ToArray();

            CollectionAssert.AreEqual(new[] { 3, 1 }, reloadedActiveOperatives.Select(item => item.Id).ToArray());
            Assert.AreEqual(1, reloadedActiveOperatives.Single(item => item.Id == 1).Skill);
        }
        finally
        {
            File.Delete(path);
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
    }

    [TestMethod]
    public void Save_PersistsSupportiveScientists()
    {
        var path = WriteTempSave();
        var outputPath = Path.Combine(Path.GetDirectoryName(path)!, "support-" + Path.GetFileName(path));

        try
        {
            var save = _service.Load(path);
            var program = save.Countries.Single().ResearchPrograms.Single(item => item.Id == 20);

            program.SetSupportScientist(0, 104);
            program.SetSupportScientist(1, null);
            program.SetSupportScientist(2, 103);

            _service.Save(save, outputPath);

            var reloaded = _service.Load(outputPath);
            var reloadedProgram = reloaded.Countries.Single().ResearchPrograms.Single(item => item.Id == 20);
            CollectionAssert.AreEqual(new[] { 104, 103 }, reloadedProgram.SupportScientistCharacterIds.ToArray());
        }
        finally
        {
            File.Delete(path);
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
    }

    [TestMethod]
    public void Save_PersistsAllianceIntelligenceAdvisors()
    {
        var path = WriteTempSave();
        var outputPath = Path.Combine(Path.GetDirectoryName(path)!, "alliance-intel-" + Path.GetFileName(path));

        try
        {
            var save = _service.Load(path);
            var country = save.Countries.Single();
            var firstSlot = country.AllianceIntelligenceSlots.Single(item => item.SlotIndex == 0);
            var secondSlot = country.AllianceIntelligenceSlots.Single(item => item.SlotIndex == 1);
            var thirdSlot = country.AllianceIntelligenceSlots.Single(item => item.SlotIndex == 2);

            firstSlot.SetAdvisorKey("MON_spy_chief");
            secondSlot.SetAdvisorKey(null);
            thirdSlot.SetAdvisorKey("SOV_vsevolod_merkulov");

            _service.Save(save, outputPath);

            var reloaded = _service.Load(outputPath);
            var reloadedCountry = reloaded.Countries.Single();

            Assert.AreEqual("MON_spy_chief", reloadedCountry.AllianceIntelligenceSlots.Single(item => item.SlotIndex == 0).CurrentAdvisorKey);
            Assert.IsNull(reloadedCountry.AllianceIntelligenceSlots.Single(item => item.SlotIndex == 1).CurrentAdvisorKey);
            Assert.AreEqual("SOV_vsevolod_merkulov", reloadedCountry.AllianceIntelligenceSlots.Single(item => item.SlotIndex == 2).CurrentAdvisorKey);
        }
        finally
        {
            File.Delete(path);
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
    }

    [TestMethod]
    public void ResetAllChanges_RestoresOriginalState()
    {
        var path = WriteTempSave();

        try
        {
            var save = _service.Load(path);
            var country = save.Countries.Single();
            var operative = save.AllOperatives.Single(item => item.RawName == "SOV_alexander_rado");
            var scientist = save.AllScientists.Single(item => item.Token == "SOV_igor_kurchatov");

            operative.SetTrait("operative_escape_artist", true);
            operative.AddNationality("VEN");
            operative.SetPortraitKey("GFX_portrait_generic_europe_male_11");
            operative.SetRawName("Александр Радо");
            scientist.SetTrait("scientist_trait_genius", true);
            scientist.SetPortraitKey("GFX_portrait_generic_europe_male_13");
            scientist.SetRawName("Игорь Курчатов");
            country.MoveResearchProgram(0, 1);
            country.ResearchPrograms[0].SetSupportScientist(0, null);
            country.ResearchPrograms[0].SetSupportScientist(1, 104);
            country.AllianceIntelligenceSlots[0].SetAdvisorKey("MON_spy_chief");

            save.ResetAllChanges();

            CollectionAssert.AreEquivalent(new[] { "operative_commando" }, operative.CurrentTraits.ToArray());
            CollectionAssert.AreEqual(new[] { "SOV", "HUN" }, operative.CurrentNationalities.ToArray());
            Assert.AreEqual("GFX_portrait_alexander_rado", operative.CurrentPortraitKey);
            Assert.AreEqual("SOV_alexander_rado", operative.RawName);
            CollectionAssert.AreEquivalent(new[] { "scientist_trait_bright" }, scientist.CurrentTraits.ToArray());
            Assert.AreEqual("GFX_portrait_generic_europe_male_01", scientist.CurrentPortraitKey);
            Assert.AreEqual("SOV_igor_kurchatov", scientist.RawName);
            CollectionAssert.AreEqual(new[] { 20, 21 }, country.ResearchPrograms.Select(item => item.Id).ToArray());
            CollectionAssert.AreEqual(new[] { 102, 103, 104 }, country.ResearchPrograms[0].SupportScientistCharacterIds.ToArray());
            Assert.IsNull(country.AllianceIntelligenceSlots[0].CurrentAdvisorKey);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string WriteTempSave()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.hoi4");
        File.WriteAllText(path, SampleSave);
        return path;
    }

private const string SampleSave =
"""
player_countries={
	SOV={
		user="Tester"
		country_leader=yes
		id=1
	}
}
character_manager={
	historical={
		character={
			id={ id=1 type=73 }
			token="SOV_alexander_rado_token"
			name="SOV_alexander_rado"
			country="---"
			portraits={
				operative={
					large="GFX_portrait_alexander_rado"
				}
			}
			operative={ id=1 type=4713 }
		}
		character={
		id={ id=101 type=73 }
		token="SOV_igor_kurchatov"
		name="SOV_igor_kurchatov"
		country="SOV"
		portraits={
			army={
				small="GFX_idea_kurchatov"
			}
			army={
				large="GFX_portrait_generic_europe_male_01"
			}
		}
		scientist={
			traits={
				"scientist_trait_bright"
			}
			skills={
				specialization_nuclear={
					level=3
				}
			}
			is_assigned=yes
			is_scientist_injured=0
		}
	}
	character={
		id={ id=102 type=73 }
		token="SOV_future_scientist"
		name="SOV_future_scientist"
		country="SOV"
		scientist={
			traits={
				"scientist_trait_fast_learner"
			}
			skills={
				specialization_rocketry={
					level=1
				}
			}
			is_assigned=no
			is_scientist_injured=0
		}
	}
	character={
		id={ id=103 type=73 }
		token="MON_helper_scientist"
		name="MON_helper_scientist"
		country="MON"
		scientist={
			traits={
				"scientist_trait_rocketry_specialist"
			}
			skills={
				specialization_rocketry={
					level=2
				}
			}
			is_assigned=yes
			is_scientist_injured=0
		}
	}
	character={
		id={ id=104 type=73 }
		token="TAN_helper_scientist"
		name="TAN_helper_scientist"
		country="TAN"
		scientist={
			traits={
				"scientist_trait_electronics_specialist"
			}
			skills={
				specialization_electronics={
					level=2
				}
			}
			is_assigned=yes
			is_scientist_injured=0
		}
	}
	character={
		id={ id=105 type=73 }
		token="SOV_derenik_azarov"
		name="Derenik Azarov"
		country="---"
		scientist={
			skills={
				specialization_nuclear={
					level=0
				}
				specialization_naval={
					level=0
				}
				specialization_air={
					level=0
				}
				specialization_land={
					level=1
				}
			}
			is_assigned=no
			is_scientist_injured=0
		}
	}
	character={
		id={ id=301 type=73 }
		token="SOV_vsevolod_merkulov"
		name="SOV_vsevolod_merkulov"
		country="SOV"
		portraits={
			army={
				large="GFX_portrait_generic_europe_male_13"
			}
		}
		advisors={
			advisor={
				slot="political_advisor"
				template="SOV_vsevolod_merkulov"
				idea_token="SOV_vsevolod_merkulov"
				traits={
					"head_of_intelligence"
				}
			}
		}
	}
	character={
		id={ id=302 type=73 }
		token="MON_spy_chief"
		name="MON_spy_chief"
		country="MON"
		portraits={
			army={
				large="GFX_portrait_generic_asia_male_02"
			}
		}
		advisors={
			advisor={
				slot="political_advisor"
				template="MON_spy_chief"
				idea_token="MON_spy_chief"
				traits={
					"head_of_intelligence"
				}
			}
		}
	}
	character={
		id={ id=303 type=73 }
		token="GER_wilhelm_canaris"
		template="GER_wilhelm_canaris"
		name="GER_wilhelm_canaris"
		country="GER"
		portraits={
			army={
				small="GFX_idea_ger_wilhelm_canaris"
			}
		}
		advisors={
			advisor={
				slot="political_advisor"
				template="GER_wilhelm_canaris"
				idea_token="GER_wilhelm_canaris"
				traits={
					"head_of_the_abwehr"
				}
			}
		}
	}
	character={
		id={ id=304 type=73 }
		token="POL_marian_rejewski"
		template="POL_marian_rejewski"
		name="POL_marian_rejewski"
		country="POL"
		portraits={
			army={
				small="GFX_idea_POL_marian_rejewski"
			}
		}
		advisors={
			advisor={
				slot="political_advisor"
				template="POL_marian_rejewski"
				idea_token="POL_marian_rejewski"
				traits={
					"mastermind_code_cracker"
				}
			}
		}
	}
	}
}
countries={
	SOV={
		cosmetic_tag=""
		politics={
			ruling_party=communism
		}
		program_status={
			project_pool={
			}
			resources={
			}
			program={
				id={ id=20 type=83 }
				country="SOV"
				province=6380
				project=sp_nuclear_reactor
				supportive_scientist={
					{
						scientist={ id=102 type=73 }
						delayed_unassigned_scientist={
							target=10
							current=0
							timed=no
						}
					}
					{
						scientist={ id=103 type=73 }
						delayed_unassigned_scientist={
							target=10
							current=0
							timed=no
						}
					}
					{
						scientist={ id=104 type=73 }
						delayed_unassigned_scientist={
							target=10
							current=0
							timed=no
						}
					}
				}
				scientist={
					scientist={ id=101 type=73 }
				}
				building="nuclear_facility"
			}
			program={
				id={ id=21 type=83 }
				country="SOV"
				province=1200
				project=sp_advanced_airframe
				building="air_facility"
			}
		}
		intelligence_agency={
			name="NKVD"
			operative={
				id={ id=1 type=4713 }
				name="SOV_alexander_rado"
				skill=2
				state=available
				traits={
					operative_commando
				}
				nationalities={
					SOV
					HUN
				}
			}
			operative={
				id={ id=3 type=4713 }
				name="Khoren Kuzma"
				female=no
				skill=1
				experience=75
				in_progress={
					operative_commando=0
					operative_linguist=75
				}
				legacy_id=0
				state=on_mission
			}
			recruitment={
				recruitable_operatives={
					{
						id={ id=2 type=4713 }
						name="SOV_recruitable_agent"
						skill=1
						state=available
						traits={
							operative_seducer
						}
						nationalities={
							SOV
						}
					}
				}
			}
		}
		characters={
			character_status={
				character={ id=101 type=73 }
				country_leader=no
				advisor=no
				unit_leader=no
				scientist=yes
			}
			character_status={
				character={ id=105 type=73 }
				country_leader=no
				advisor=no
				unit_leader=no
				scientist=yes
			}
			character_status={
				character={ id=200 type=73 }
				country_leader=no
				advisor=no
				unit_leader=no
				scientist=no
			}
			recruit_scientist={
				scientist={ id=102 type=73 }
			}
		}
	}
}
faction={
	id={ id=3 type=88 }
	members={
		"SOV"
		"MON"
		"TAN"
	}
	upgrades={
		slots={
			{
				owner="SOV"
				spymaster_change_date="1937.1.1.1"
				modifier={
					name="Руководитель разведки"
				}
				spymaster={
					name="Руководитель разведки"
				}
			}
			{
				owner="SOV"
				advisor=SOV_vsevolod_merkulov
				spymaster_change_date="1937.5.9.5"
				modifier={
					name="Начальник оперативного штаба"
					intelligence_operation_speed=0.05
				}
				spymaster={
					name="Начальник оперативного штаба"
					intelligence_operation_speed=0.1
				}
			}
			{
				owner="SOV"
				spymaster_change_date="1937.5.9.5"
				modifier={
					name="Начальник контрразведки"
					intelligence_agency_defense=0.05
				}
				spymaster={
					name="Начальник контрразведки"
					intelligence_agency_defense=0.1
				}
			}
			{
				owner="SOV"
				spymaster_change_date="1937.5.9.5"
				modifier={
					name="Начальник криптологической службы"
					decryption_power_factor=0.05
				}
				spymaster={
					name="Начальник криптологической службы"
					decryption_power_factor=0.1
				}
			}
		}
	}
}
""";
}
