using BossMonitor.Core;
using Xunit;

namespace BossMonitor.Tests;

public class ReaderRegressionTests
{
    [Theory]
    [InlineData(true, "Planned")]
    [InlineData(false, "NotPlanned")]
    public void SantaDecisionAndBlockDoNotCreateLifeInstances(bool planned, string expected)
    {
        using var f = new LogFixture();
        f.Start("Shoreline");
        f.Append("09:00:01.000", "Load data internal:normal gifter");
        f.Append("09:00:01.001", "BOSS_WAVE info: BossName: gifter, BossChance: 100, BossZone: ");
        f.Poll();
        Assert.Null(f.Reader.Current.Gifter);
        f.Append("09:00:02.000", $"Init Boss wave:gifter ShallSpawn:{planned} BossChance:100");
        f.Poll();
        var santa = Assert.IsType<BossState>(f.Reader.Current.Gifter);
        Assert.Equal(expected, santa.Status);
        Assert.Empty(santa.LifeInstances);
        Assert.Empty(f.Reader.Current.Bosses);
        f.Append("09:00:03.000", "Bot role:gifter not spawned cause blocked");
        f.Poll();
        Assert.Equal("Blocked", f.Reader.Current.Gifter!.Status);
        Assert.Equal(100, f.Reader.Current.Gifter!.SpawnChance);
        Assert.Null(f.Reader.Current.OtherBlockedRoles);
    }

    [Fact]
    public void SantaActivationDeathAndRaidEndStaySeparateFromScavs()
    {
        using var f = new LogFixture();
        f.Start("Shoreline");
        f.Append("09:00:01.000", "Bot activate id:2 role:GIFTER profileId:santaA pos:(1, 2, 3)");
        f.Append("09:00:01.001", "Bot activate id:2 role:gifter profileId:santaA pos:(1, 2, 3)");
        f.Append("09:00:01.002", "Bot activate id:3 role:assault profileId:scavA pos:(4, 5, 6)");
        f.Poll();
        var santa = Assert.IsType<BossState>(f.Reader.Current.Gifter);
        Assert.Single(santa.LifeInstances);
        Assert.Null(santa.SpawnChance);
        Assert.Equal("Confirmed", santa.Status);
        f.Append("09:00:02.000", "Init Boss wave:gifter ShallSpawn:False BossChance:50");
        f.Append("09:00:02.001", "Bot role:gifter not spawned cause blocked");
        f.Append("09:00:03.000", "bot dispose:2");
        f.Append("09:00:03.001", "BotDied pos:(7, 8, 9)");
        f.Append("09:00:04.000", "Bot activate id:4 role:gifter profileId:santaB pos:(3, 2, 1)");
        File.AppendAllText(f.Application, LogFixture.Line("09:00:05.000", "application|MatchingCompleted:0") +
            LogFixture.Line("09:00:05.001", "application|RaidId:next, Count:0, Locations:Woods ->"));
        f.Poll();
        var raid = f.Reader.Raids[0];
        santa = raid.Gifter!;
        Assert.Equal("Confirmed", santa.Status);
        Assert.Equal(new DateTime(2000, 1, 1, 9, 0, 1), santa.At);
        Assert.Equal(2, santa.Count);
        Assert.Equal("DeadConfirmed", santa.LifeInstances[0].LifeStatus);
        Assert.Equal("DeathUnconfirmedAtEnd", santa.LifeInstances[1].LifeStatus);
        Assert.Null(Assert.Single(raid.Scavs.LifeInstances).DiedAt);
        Assert.Null(f.Reader.Current.Gifter);
    }

    [Fact]
    public void KnightBlockCancelsTheGroupPlanButActivationsTakePriority()
    {
        using var f = new LogFixture();
        f.Start("Shoreline");
        f.Append("09:00:01.000", "Init Boss wave:bossKnight ShallSpawn:True BossChance:30");
        f.Append("09:00:02.000", "bot role blocked:bossKnight");
        f.Poll();
        Assert.Equal("Planned", f.Reader.Current.Bosses["bossKnight"].Status);

        f.Append("09:00:03.000", "Bot activate id:5 role:followerBirdEye profileId:bird");
        f.Append("09:00:04.000", "Bot role:bossKnight not spawned cause blocked");
        f.Poll();
        var bosses = f.Reader.Current.Bosses;
        foreach (string role in new[] { "bossKnight", "followerBigPipe" })
        {
            Assert.Equal("Blocked", bosses[role].Status);
            Assert.Equal(30, bosses[role].SpawnChance);
            Assert.Equal(new DateTime(2000, 1, 1, 9, 0, 4), bosses[role].At);
            Assert.Empty(bosses[role].LifeInstances);
        }
        Assert.Equal("Confirmed", bosses["followerBirdEye"].Status);

        f.Append("09:00:05.000", "Bot activate id:6 role:bossKnight profileId:knight");
        f.Poll();
        Assert.Equal("Confirmed", f.Reader.Current.Bosses["bossKnight"].Status);
        Assert.Single(f.Reader.Current.Bosses["bossKnight"].LifeInstances);
    }

    [Fact]
    public void ExplicitBlockOnlyAffectsTheNamedBossUntilANewPlan()
    {
        using var f = new LogFixture();
        f.Start("Shoreline");
        f.Append("09:00:01.000", "Init Boss wave:bossSanitar ShallSpawn:True BossChance:75");
        f.Append("09:00:02.000", "Bot role:bossPartisan not spawned cause blocked");
        f.Poll();
        Assert.Equal("Blocked", f.Reader.Current.Bosses["bossPartisan"].Status);
        Assert.Null(f.Reader.Current.Bosses["bossPartisan"].SpawnChance);
        Assert.Equal("Planned", f.Reader.Current.Bosses["bossSanitar"].Status);

        f.Append("09:00:03.000", "Init Boss wave:bossPartisan ShallSpawn:True BossChance:25");
        f.Poll();
        Assert.Equal("Planned", f.Reader.Current.Bosses["bossPartisan"].Status);
    }

    [Fact]
    public void BlocksReachEveryRoleFamilyWithoutCreatingLifeInstances()
    {
        using var f = new LogFixture();
        f.Start();
        string[] roles = ["assaultGroup", "exUsecFree", "pmcBot", "infectedScreamer", "infectedTagilla",
            "shooterBTR", "followerSanitar", "blackDivision"];
        foreach (string role in roles)
            f.Append("09:00:01.000", $"Bot role:{role} not spawned cause blocked");
        f.Poll();
        var raid = f.Reader.Current;
        BossState[] states = [raid.Scavs, raid.SpecialAis["exUsec"], raid.SpecialAis["pmcBot"],
            raid.InfectedScreamer, raid.InfectedTagilla, raid.Btr!, raid.Followers["followerSanitar"]];
        Assert.All(states, state =>
        {
            Assert.Equal("Blocked", state.Status);
            Assert.Empty(state.LifeInstances);
        });
        Assert.Contains("blackDivision", raid.OtherBlockedRoles!);

        foreach (string role in roles)
            f.Append("09:00:02.000", $"Bot activate id:4 role:{role} profileId:{role}");
        f.Append("09:00:03.000", "Bot role:assault not spawned cause blocked");
        f.Append("09:00:03.001", "Bot role:blackDivision not spawned cause blocked");
        f.Poll();
        raid = f.Reader.Current;
        Assert.Empty(raid.OtherBlockedRoles!);
        Assert.Equal("Confirmed", raid.Scavs.Status);
        Assert.Single(raid.Scavs.LifeInstances);
        Assert.Equal("Confirmed", raid.SpecialAis["exUsec"].Status);
        Assert.Equal("Confirmed", raid.Btr!.Status);
    }

    [Fact]
    public void PmcBlockRetiresOneMatchingPlanWithoutRemovingActivatedBots()
    {
        using var f = new LogFixture();
        f.Start();
        f.Append("09:00:01.000", "Init Boss wave:pmcBEAR ShallSpawn:True BossChance:100");
        f.Append("09:00:01.001", "Init Boss wave:pmcUSEC ShallSpawn:True BossChance:100");
        File.AppendAllText(f.Application, LogFixture.Line("09:00:02.000", "application|GameStarted:0"));
        f.Append("09:00:03.000", "Init Boss wave:pmcBEAR ShallSpawn:True BossChance:50");
        f.Append("09:00:04.000", "Bot role:pmcBEAR not spawned cause blocked");
        f.Poll();
        var bear = f.Reader.Current.Pmcs["pmcBEAR"];
        Assert.Equal(1, bear.BlockedAdditionalWaves);
        Assert.Equal(2, bear.PlannedWaves);
        Assert.Equal(1, bear.RemainingPlans);
        Assert.False(PmcCardSummary.From(f.Reader.Current).AdditionalSpawnPlanned);
        Assert.Equal("Planned", bear.Status);
        f.Append("09:00:05.000", "Bot role:pmcBEAR not spawned cause blocked");
        f.Poll();
        Assert.Equal("Blocked", f.Reader.Current.Pmcs["pmcBEAR"].Status);
        Assert.Equal("Planned", f.Reader.Current.Pmcs["pmcUSEC"].Status);
        f.Append("09:00:06.000", "Bot activate id:3 role:pmcBEAR profileId:bear");
        f.Append("09:00:07.000", "Bot role:pmcBEAR not spawned cause blocked");
        f.Poll();
        bear = f.Reader.Current.Pmcs["pmcBEAR"];
        Assert.Equal("Confirmed", bear.Status);
        Assert.Single(bear.LifeInstances);
        Assert.Equal(3, bear.BlockedSpawns);
        Assert.Equal(0, bear.RemainingPlans);
    }

    [Theory]
    [InlineData("exUsec", "exUsec")]
    [InlineData("exUsecFree", "exUsec")]
    [InlineData("pmcBot", "pmcBot")]
    public void SpecialAiKeepsItsOwnCountZoneAndCoordinates(string role, string canonicalRole)
    {
        using var f = new LogFixture();
        f.Start();
        f.Append("09:00:01.000", $"Bot activate id:2 role:{role} profileId:specialA pos:(1, 2, 3)");
        f.Append("09:00:01.001", $"Group set boss. groupName:ZoneFixture [Boss] botBoss.Id:2 bossType:{role}");
        f.Append("09:00:01.002", "Bot activate id:3 role:assault profileId:scavA pos:(4, 5, 6)");
        f.Append("09:00:02.000", "bot dispose:2");
        f.Append("09:00:02.001", "BotDied pos:(7, 8, 9)");
        f.Poll();
        var special = Assert.Single(f.Reader.Current.SpecialAis[canonicalRole].LifeInstances);
        Assert.Equal("ZoneFixture", special.Zone);
        Assert.Equal("1, 2, 3", special.Position);
        Assert.Equal("7, 8, 9", special.DeathPosition);
        Assert.Equal("DeadConfirmed", special.LifeStatus);
        Assert.Null(Assert.Single(f.Reader.Current.Scavs.LifeInstances).DiedAt);
    }

    [Theory]
    [InlineData(999, 0, true)]
    [InlineData(1000, 0, true)]
    [InlineData(1001, 0, false)]
    [InlineData(1, 63, true)]
    [InlineData(1, 64, false)]
    public void DeathRequiresTightTimeAndLinePairing(int delayMs, int interveningRows, bool dead)
    {
        using var f = new LogFixture();
        f.Start();
        f.Append("09:00:01.000", "Bot activate id:2 role:bossKilla profileId:bossA pos:(1, 2, 3)");
        f.Append("09:00:02.000", "bot dispose:2");
        File.AppendAllText(f.Ai, string.Concat(Enumerable.Repeat("unrelated row\n", interveningRows)));
        f.Append(new DateTime(2000, 1, 1, 9, 0, 2).AddMilliseconds(delayMs).ToString("HH:mm:ss.fff"), "BotDied pos:(7, 8, 9)");
        f.Poll();
        var boss = Assert.Single(f.Reader.Current.Bosses["bossKilla"].LifeInstances);
        Assert.Equal(dead, boss.DiedAt != null);
        Assert.Equal(dead ? "7, 8, 9" : "", boss.DeathPosition);
    }

    [Fact]
    public void DeathInAnotherFileCannotConsumePendingDisposal()
    {
        using var f = new LogFixture();
        f.Start();
        f.Append("09:00:01.000", "Bot activate id:2 role:assault profileId:scavA pos:(1, 2, 3)");
        f.Append("09:00:02.000", "bot dispose:2");
        File.WriteAllText(Path.Combine(f.Session, "fixture aiData_001.log"), LogFixture.Line("09:00:02.001", "aiData|BotDied pos:(7, 8, 9)"));
        f.Poll();
        Assert.Null(Assert.Single(f.Reader.Current.Scavs.LifeInstances).DiedAt);
    }

    [Theory]
    [InlineData("impossible", "pmcBEAR", 1, 0, "impossible")]
    [InlineData("IMPOSSIBLE", "pmcBEAR", 1, 0, "impossible")]
    [InlineData("hard", "pmcBEAR", 1, 0, "hard")]
    [InlineData("normal", "pmcBEAR", 1, 0, "normal")]
    [InlineData("easy", "pmcBEAR", 1, 0, "easy")]
    [InlineData("unsupported", "pmcBEAR", 1, 0, "")]
    [InlineData("impossible", "pmcUSEC", 1, 0, "")]
    [InlineData("impossible", "pmcBEAR", 2000, 0, "impossible")]
    [InlineData("impossible", "pmcBEAR", 2001, 0, "")]
    [InlineData("impossible", "pmcBEAR", 1, 63, "impossible")]
    [InlineData("impossible", "pmcBEAR", 1, 64, "")]
    public void DifficultyUsesProfileDataIdRoleAndBoundedPairing(string difficulty, string spawnRole, int delayMs, int interveningRows, string expected)
    {
        using var f = new LogFixture();
        f.Start();
        f.Append("09:00:01.000", "Profile for bot typeA taken dataId:50:  profileId:pmcA");
        File.AppendAllText(f.Ai, string.Concat(Enumerable.Repeat("unrelated row\n", interveningRows)));
        f.Append(new DateTime(2000, 1, 1, 9, 0, 1).AddMilliseconds(delayMs).ToString("HH:mm:ss.fff"), $"Activate bots: Side:Savage Type:{spawnRole}  BotDifficulty:{difficulty}  id:999  spawnPoints:1  id:50");
        f.Append("09:00:05.000", "Bot activate id:2 role:pmcBEAR profileId:pmcA pos:(1, 2, 3)");
        f.Poll();
        Assert.Equal(expected, Assert.Single(f.Reader.Current.Pmcs["pmcBEAR"].LifeInstances).PmcDifficulty);
    }

    [Theory]
    [InlineData("hard", 2, "hard")]
    [InlineData("impossible", 2, "impossible")]
    [InlineData("impossible", 0, "")]
    public void DifficultyWithMultipleSpawnPointsOnlyAppliesToTheLinkedProfile(string difficulty, int spawnPoints, string expected)
    {
        using var f = new LogFixture();
        f.Start();
        f.Append("09:00:01.000", "Profile for bot typeA taken dataId:50: profileId:pmcA");
        f.Append("09:00:01.001", $"Activate bots: Type:pmcBEAR BotDifficulty:{difficulty} id:999 spawnPoints:{spawnPoints} id:50");
        f.Append("09:00:01.002", "Bot activate id:2 role:pmcBEAR profileId:pmcA pos:(1, 2, 3)");
        f.Append("09:00:01.003", "Bot activate id:3 role:pmcBEAR profileId:pmcB pos:(4, 5, 6)");
        f.Poll();

        Assert.Collection(f.Reader.Current.Pmcs["pmcBEAR"].LifeInstances,
            pmc => Assert.Equal(expected, pmc.PmcDifficulty),
            pmc => Assert.Empty(pmc.PmcDifficulty));
    }

    [Fact]
    public void UnknownAndConflictingDifficultiesStayUnclassified()
    {
        using var f = new LogFixture();
        f.Start();
        f.Append("09:00:01.000", "Profile for bot typeA taken dataId:50: profileId:pmcA");
        f.Append("09:00:01.001", "Activate bots: Type:pmcBEAR BotDifficulty:impossible id:999 spawnPoints:1 id:50");
        f.Append("09:00:01.002", "Bot activate id:2 role:pmcBEAR profileId:pmcA pos:(1, 2, 3)");
        f.Append("09:00:01.003", "Bot activate id:3 role:pmcBEAR profileId:pmcUnknown pos:(1, 2, 3)");
        f.Poll();
        Assert.Equal("impossible", f.Reader.Current.Pmcs["pmcBEAR"].LifeInstances[0].PmcDifficulty);
        Assert.Equal("", f.Reader.Current.Pmcs["pmcBEAR"].LifeInstances[1].PmcDifficulty);
        f.Append("09:00:02.000", "Profile for bot typeA taken dataId:51: profileId:pmcA");
        f.Append("09:00:02.001", "Activate bots: Type:pmcBEAR BotDifficulty:normal id:999 spawnPoints:1 id:51");
        f.Poll();
        Assert.All(f.Reader.Current.Pmcs["pmcBEAR"].LifeInstances, i => Assert.Equal("", i.PmcDifficulty));
    }

    [Fact]
    public void PartialUtf8RowsAndMirroredOutputDoNotDuplicateScavs()
    {
        using var f = new LogFixture();
        f.Start();
        byte[] row = System.Text.Encoding.UTF8.GetBytes(LogFixture.Line("09:00:01.000", "aiData|Bot activate id:2 role:assault profileId:scavA name:가 pos:(1, 2, 3)"));
        int split = Array.IndexOf(row, (byte)0xEA) + 1;
        File.WriteAllBytes(f.Ai, row[..split]);
        f.Poll();
        Assert.Empty(f.Reader.Current.Scavs.LifeInstances);
        using (var stream = File.Open(f.Ai, FileMode.Append)) stream.Write(row.AsSpan(split));
        File.WriteAllBytes(f.Output, row);
        f.Poll(); f.Poll();
        Assert.Single(f.Reader.Current.Scavs.LifeInstances);
        f.Append("09:00:02.000", "bot dispose:2");
        File.AppendAllText(f.Ai, "2000-01-01 09:00:02.001|fixture|Trace|aiData|BotDied pos:(7, 8,");
        f.Poll();
        Assert.Null(f.Reader.Current.Scavs.LifeInstances[0].DiedAt);
        File.AppendAllText(f.Ai, " 9)\n");
        f.Poll();
        Assert.Equal("7, 8, 9", f.Reader.Current.Scavs.LifeInstances[0].DeathPosition);
    }

    [Fact]
    public void AssaultGroupDeathsCountInBothScavCardAndPlayerKills()
    {
        using var f = new LogFixture();
        f.Start("bigmap");
        f.Append("09:00:01.000", "AIDATA create Player id:1 isAI:False name:FixturePlayer Standing:0");
        f.Append("09:00:02.000", "Bot activate id:2 role:assault profileId:scavA pos:(1, 2, 3)");
        for (int id = 3; id <= 5; id++)
            f.Append("09:00:03.000", $"Bot activate id:{id} role:assaultGroup profileId:groupScav{id} pos:(4, 5, 6)");

        for (int id = 3; id <= 5; id++)
        {
            string time = $"09:00:{id + 1:D2}";
            f.Append($"{time}.000", $"bot get hit from enemy. botId:{id} from:FixturePlayer");
            f.Append($"{time}.001", $"bot dispose:{id}");
            f.Append($"{time}.002", $"BotDied pos:({id}, 8, 9)");
        }
        f.Poll();

        var raid = f.Reader.Current;
        Assert.Equal(3, raid.PlayerKills);
        Assert.Equal(4, raid.Scavs.Count);
        Assert.Equal("scavA", Assert.Single(raid.Scavs.LifeInstances, i => i.DiedAt == null).Profile);
        Assert.All(raid.Scavs.LifeInstances.Where(i => i.DiedAt != null),
            i => Assert.Equal("DeadConfirmed", i.LifeStatus));
    }

    [Fact]
    public void ReusedBotIdKeepsDeathsOnTheirOwnProfiles()
    {
        using var f = new LogFixture();
        f.Start();
        foreach (var (profile, second, position) in new[] { ("scavA", 1, "1, 2, 3"), ("scavB", 4, "4, 5, 6") })
        {
            f.Append($"09:00:{second:D2}.000", $"Bot activate id:2 role:assault profileId:{profile} pos:(0, 0, 0)");
            f.Append($"09:00:{second + 1:D2}.000", "bot dispose:2");
            f.Append($"09:00:{second + 1:D2}.001", $"BotDied pos:({position})");
        }
        f.Poll();
        Assert.Collection(f.Reader.Current.Scavs.LifeInstances,
            i => { Assert.Equal("scavA", i.Profile); Assert.Equal("1, 2, 3", i.DeathPosition); },
            i => { Assert.Equal("scavB", i.Profile); Assert.Equal("4, 5, 6", i.DeathPosition); });
    }

    [Fact]
    public void IdenticalPmcWavePlansAreSeparateCanonicalRows()
    {
        using var f = new LogFixture();
        f.Start();
        f.Append("09:00:01.000", "Init Boss wave:pmcBEAR ShallSpawn:True BossChance:100");
        f.Append("09:00:01.000", "Init Boss wave:pmcBEAR ShallSpawn:True BossChance:100");
        File.WriteAllText(f.Output, File.ReadAllText(f.Ai));
        f.Poll();
        Assert.Equal(2, f.Reader.Current.Pmcs["pmcBEAR"].InitialPlannedWaves);
    }

    [Fact]
    public void TransitEndsOldRaidAndClearsInfectedAndDifficultyAssociations()
    {
        using var f = new LogFixture();
        f.Start();
        f.Append("09:00:01.000", "Bot activate id:2 role:infectedScreamer profileId:infectedA pos:(1, 2, 3)");
        f.Append("09:00:01.001", "Bot activate id:3 role:infectedScreamer profileId:infectedB pos:(4, 5, 6)");
        f.Append("09:00:02.000", "bot dispose:2");
        f.Append("09:00:02.001", "BotDied pos:(7, 8, 9)");
        f.Append("09:00:03.000", "Profile for bot typeA taken dataId:50: profileId:pmcA");
        f.Append("09:00:03.001", "Activate bots: Type:pmcBEAR BotDifficulty:impossible id:999 spawnPoints:1 id:50");
        File.AppendAllText(f.Application, LogFixture.Line("09:00:04.000", "application|RaidId:fixtureRaid, Count:0, Locations:Lighthouse -> RezervBase -> "));
        f.Append("09:00:05.000", "Bot activate id:4 role:pmcBEAR profileId:pmcA pos:(1, 2, 3)");
        f.Poll();
        Assert.Equal(2, f.Reader.Raids.Count);
        var oldRaid = f.Reader.Raids[0];
        Assert.True(oldRaid.Ended);
        Assert.Equal("DeadConfirmed", oldRaid.InfectedScreamer.LifeInstances[0].LifeStatus);
        Assert.Equal("DeathUnconfirmedAtEnd", oldRaid.InfectedScreamer.LifeInstances[1].LifeStatus);
        Assert.Equal("RezervBase", f.Reader.Current.Map);
        Assert.Empty(f.Reader.Current.InfectedScreamer.LifeInstances);
        Assert.Equal("", Assert.Single(f.Reader.Current.Pmcs["pmcBEAR"].LifeInstances).PmcDifficulty);
    }

    [Fact]
    public void TruncatedFileRebuildsInsteadOfRetainingStaleInstances()
    {
        using var f = new LogFixture();
        f.Start();
        f.Append("09:00:01.000", "Bot activate id:2 role:assault profileId:scavA pos:(1, 2, 3)");
        f.Poll();
        Assert.Single(f.Reader.Current.Scavs.LifeInstances);
        File.WriteAllText(f.Ai, "");
        f.Poll();
        Assert.Empty(f.Reader.Current.Scavs.LifeInstances);
    }

    [Fact]
    public void NewLogSessionDoesNotKeepPreviousRaidInstances()
    {
        using var f = new LogFixture();
        f.Start();
        f.Append("09:00:01.000", "Bot activate id:2 role:pmcBot profileId:raiderA pos:(1, 2, 3)");
        f.Poll();
        Assert.Single(f.Reader.Current.SpecialAis["pmcBot"].LifeInstances);
        string next = Path.Combine(f.Root, "Logs", "log_2000.01.01_10-00-00_fixture");
        Directory.CreateDirectory(next);
        File.WriteAllText(Path.Combine(next, "fixture application_000.log"),
            LogFixture.Line("10:00:00.000", "application|MatchingCompleted:0") +
            LogFixture.Line("10:00:00.001", "application|RaidId:nextRaid, Count:0, Locations:Woods -> "));
        f.Poll();
        Assert.Single(f.Reader.Raids);
        Assert.Equal("Woods", f.Reader.Current.Map);
        Assert.Empty(f.Reader.Current.SpecialAis);
    }

    [Fact]
    public void RaidEndMarksSurvivorsUnconfirmedAndIgnoresLaterActivations()
    {
        using var f = new LogFixture();
        f.Start();
        f.Append("09:00:01.000", "Bot activate id:2 role:assault profileId:scavA pos:(1, 2, 3)");
        f.Append("09:00:01.001", "Bot activate id:3 role:infectedScreamer profileId:infectedA pos:(4, 5, 6)");
        File.WriteAllText(Path.Combine(f.Session, "fixture backend_000.log"),
            LogFixture.Line("09:00:02.000", "backend|---> Request /client/match/local/end"));
        f.Append("09:00:03.000", "Bot activate id:4 role:assault profileId:lateScav pos:(1, 2, 3)");
        f.Poll();
        Assert.True(f.Reader.Current.Ended);
        Assert.Equal("DeathUnconfirmedAtEnd", Assert.Single(f.Reader.Current.Scavs.LifeInstances).LifeStatus);
        Assert.Equal("DeathUnconfirmedAtEnd", Assert.Single(f.Reader.Current.InfectedScreamer.LifeInstances).LifeStatus);
    }
}
