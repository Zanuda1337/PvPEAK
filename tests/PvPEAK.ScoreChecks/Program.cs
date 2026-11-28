using System;
using System.Linq;
using System.Collections.Generic;
using PvPEAK.Model;

static class Program
{
    static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
    static bool Near(double a, double b) => Math.Abs(a - b) < 0.000001;
    static LevelProgress Team(int count) {
        var state = new LevelProgress(Enumerable.Range(0, count).Select(i => i.ToString()));
        for (int i = 0; i < count; i++) state.RecordProgress(i.ToString(), 1, 450);
        state.RecordFinish("0", 450);
        return state;
    }
    static void Main() {
        Assert(HillArena.IsOnSummit(7, HillArena.SummitHeight, 67), "summit center outside");
        Assert(HillArena.IsOnSummit(10.48, HillArena.SummitHeight, 67), "summit expansion missing");
        Assert(!HillArena.IsOnSummit(11, HillArena.SummitHeight, 67), "summit too large");
        Assert(!HillArena.IsOnSummit(7, HillArena.SummitHeight - 0.51, 67), "summit lower height limit missing");
        Assert(!HillArena.IsOnSummit(7, HillArena.SummitHeight + 1.01, 67), "summit upper height limit missing");
        var spawnFirst = HillArena.SpawnAt(0, 4);
        Assert(Near(spawnFirst.X, HillArena.Spawn[0].X) && Near(spawnFirst.Z, HillArena.Spawn[0].Z), "spawn contour was scaled");
        var spawnQuarter = HillArena.SpawnAt(1, 4);
        Assert(Math.Sqrt(Math.Pow(spawnQuarter.X - spawnFirst.X, 2) + Math.Pow(spawnQuarter.Z - spawnFirst.Z, 2)) > 9.9, "spawn points not spaced along the perimeter");
        var standing = new HillRules.Presence(1, true, true, true);
        var lying = new HillRules.Presence(2, true, true, false);
        var away = new HillRules.Presence(2, true, false, false);
        var unknown = new HillRules.Presence(2, false, false, false);
        Assert(HillRules.Scorer(new[] { standing, away }) == 1, "sole standing player must score");
        Assert(HillRules.Scorer(new[] { standing, lying }) == 0, "lying player must contest");
        Assert(HillRules.Scorer(new[] { lying }) == 0, "lying player must not score");
        Assert(HillRules.Scorer(new[] { standing, unknown }) == 0, "unknown player must block scoring");
        Assert(HillRules.HasReadinessConfirmation(true, false), "host must not wait for its own Photon property");
        Assert(!HillRules.HasReadinessConfirmation(false, false), "remote player must confirm readiness");
        Assert(HillRules.HasReadinessConfirmation(false, true), "remote readiness confirmation ignored");
        var solo = Team(1); var three = Team(3); var five = Team(5);
        var a = LevelScoring.Calculate(solo, 1, 900, 100, 25);
        var b = LevelScoring.Calculate(three, 1, 900, 100, 25);
        var c = LevelScoring.Calculate(five, 1, 900, 100, 25);
        Assert(Near(a.Total, b.Total) && Near(b.Total, c.Total), "team size changed score");
        Assert(b.Support <= 25 && Near(b.FirstFinish, 125), "speed factor or support cap");
        Assert(Near(LevelScoring.Calculate(three, 3, 900, 100, 25).Support, b.Support * 3), "level multiplier missing from support");
        five.SetConnected("2", false);
        Assert(LevelScoring.Calculate(five, 1, 900, 100, 25).Support < c.Support, "disconnected player must count as zero");
        five.SetConnected("2", true);
        Assert(Near(LevelScoring.Calculate(five, 1, 900, 100, 25).Total, c.Total), "reconnection lost progress");
        Assert(!five.RecordProgress("new", 1, 450), "new player added mid-level");
        var noFinish = new LevelProgress(new[] { "0" }); noFinish.RecordProgress("0", 0.8f, 450);
        Assert(Near(LevelScoring.Calculate(noFinish, 1, 900, 100, 25).Total, 0), "no finish awarded points");
        five.SetConnected("0", false);
        Assert(Near(LevelScoring.Calculate(five, 1, 900, 100, 25).FirstFinish, c.FirstFinish), "finish score lost on disconnect");
        Assert(Near(LevelScoring.Calculate(five, 1, 900, 100, 25, 400).FirstFinish, LevelScoring.Calculate(three, 1, 900, 100, 25, 400).FirstFinish), "tie time differs");
        five.Close(); Assert(!five.SetConnected("2", false), "closed level mutated");
        var rosters = new Dictionary<string, System.Collections.Generic.IEnumerable<string>> {
            ["red"] = new[] { "r1", "r2" }, ["blue"] = new[] { "b1" }, ["green"] = new[] { "g1" }
        };
        var level = new ScoreLevel(rosters, 1, 900, 100, 25, 0.1);
        level.RecordFinish("r1", 100); level.RecordFinish("b1", 100.09);
        var live = level.GetScores();
        Assert(Near(live["red"].FirstFinish, live["blue"].FirstFinish), "simultaneous teams differ");
        Assert(Near(live["red"].Support, 0) && live["blue"].Support > 0, "support awarded before team finishes");
        Assert(Near(live["green"].Total, 0), "team without finisher awarded points");
        level.RecordProgress("r2", 0.5f, 300); level.SetConnected("r2", false);
        level.Close();
        Assert(Near(level.GetScores()["red"].Support, 0), "disconnected support must remain zero");
        Assert(!level.SetConnected("r2", true), "closed level accepted reconnection");
        var match = new ScoreMatch();
        var equalTeams = new Dictionary<string, System.Collections.Generic.IEnumerable<string>> {
            ["red"] = new[] { "r1" }, ["blue"] = new[] { "b1" }
        };
        match.StartLevel(0, equalTeams, 1, 900, 100, 25, 0.1);
        match.CurrentLevel!.RecordFinish("r1", 100); match.CurrentLevel.RecordFinish("b1", 100);
        Assert(match.GetLiveTotals()["red"] > 0 && match.Totals.Count == 0, "live scores prematurely finalized");
        Assert(!match.CloseIfExpired(1799), "level timed out early");
        Assert(match.CloseIfExpired(1800) && !match.CloseLevel(), "level timeout was not idempotent");
        Assert(match.History.Count == 1 && match.GetWinningTeams().Count == 2, "history or tied winners incorrect");
        match.StartLevel(1, equalTeams, 3, 900, 100, 25, 0.1, 12345);
        match.CurrentLevel!.RecordFinish("r1", 200); match.CurrentLevel.SetConnected("r1", false);
        var serialized = System.Text.Json.JsonSerializer.Serialize(ScoreSnapshot.Capture(match));
        var restored = System.Text.Json.JsonSerializer.Deserialize<ScoreSnapshot>(serialized)!.Restore();
        Assert(restored.History.Count == 1 && restored.CurrentLevelNumber == 1 && restored.CurrentStartTime == 12345, "snapshot lost level history or clock");
        Assert(Near(restored.GetLiveTotals()["red"], match.GetLiveTotals()["red"]), "snapshot changed score");
        Assert(!restored.CurrentLevel!.Teams["red"].Players["r1"].IsConnected, "snapshot lost disconnect");
        Assert(restored.LastCompletedLevel != null && restored.LastCompletedLevel.IsClosed &&
            restored.LastCompletedLevel.Teams["red"].Players["r1"].FinishTime == 100, "snapshot lost completed level details");
        restored.CurrentLevel.SetConnected("r1", true);
        Assert(restored.GetLiveTotals()["red"] > match.GetLiveTotals()["red"], "snapshot lost reconnect progress");
        match.CloseLevel();
        Assert(match.History.Count == 2 && match.GetWinningTeams().Single() == "red", "totals across levels incorrect");
        match.Finish();
        var completedSnapshot = System.Text.Json.JsonSerializer.Deserialize<ScoreSnapshot>(System.Text.Json.JsonSerializer.Serialize(ScoreSnapshot.Capture(match)))!;
        var completedMatch = completedSnapshot.Restore();
        Assert(completedMatch.IsFinished && completedMatch.LastCompletedLevel != null &&
            !completedMatch.LastCompletedLevel.Teams["red"].Players["r1"].IsConnected, "finished match details not preserved");
        Console.WriteLine("Score scenarios passed");
    }
}
