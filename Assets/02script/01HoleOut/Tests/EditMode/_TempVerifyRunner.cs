using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HoleOut.Core;
using HoleOut.EditorTools;
using HoleOut.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace HoleOut.Tests
{
    [InitializeOnLoad]
    public static class TempVerifyRunner
    {
        const string CampaignPath = "Assets/07data/HoleOutCampaign.asset";
        const string ScratchDir = @"C:\Users\Laptop\.gemini\antigravity\brain\b45cd05f-ab7b-4c61-aae9-37ed80501bc8\scratch";
        const string AllFlag = ScratchDir + @"\run_all.flag";
        const string ApplyFlag = ScratchDir + @"\run_apply.flag";
        const string ApplyOut = ScratchDir + @"\apply_result.txt";
        const string TestFlag = ScratchDir + @"\run_tests.flag";
        const string TestOut = ScratchDir + @"\editmode_tests.txt";
        const string PlayFlag = ScratchDir + @"\run_play.flag";
        const string PlayOut = ScratchDir + @"\play_result.txt";
        const string PlayKey = "TempVerifyRunner.PlayVerify";
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly (double dt, int? seed)[] Checks = { (1 / 30.0, null), (1 / 30.0, 1), (1 / 60.0, 2), (1 / 20.0, 9) };
        static IEnumerator _playSteps;
        static double _playDeadline;
        static bool _chainPlayAfterTests;

        static TempVerifyRunner()
        {
            EditorApplication.update += PollTriggers;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        static void PollTriggers()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                if (File.Exists(AllFlag))
                {
                    File.Delete(AllFlag);
                    try
                    {
                        File.WriteAllText(ApplyOut, RunApply());
                        _chainPlayAfterTests = true;
                        RunEditModeTests();
                    }
                    catch (Exception e) { File.WriteAllText(ApplyOut, "ERROR:\n" + e); }
                }
                else if (File.Exists(ApplyFlag))
                {
                    File.Delete(ApplyFlag);
                    try { File.WriteAllText(ApplyOut, RunApply()); }
                    catch (Exception e) { File.WriteAllText(ApplyOut, "ERROR:\n" + e); }
                }
                else if (File.Exists(TestFlag))
                {
                    File.Delete(TestFlag);
                    _chainPlayAfterTests = false;
                    RunEditModeTests();
                }
                else if (File.Exists(PlayFlag))
                {
                    File.Delete(PlayFlag);
                    StartPlayVerify();
                }
            }
        }

        static void RunEditModeTests()
        {
            File.WriteAllText(TestOut, "RUNNING\n");
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            var collector = new TestCollector(api);
            api.RegisterCallbacks(collector);
            api.Execute(new ExecutionSettings(new Filter { testMode = TestMode.EditMode }));
        }

        sealed class TestCollector : ICallbacks
        {
            readonly TestRunnerApi _api;
            readonly List<string> _failed = new List<string>();
            int _passed, _skipped;
            public TestCollector(TestRunnerApi api) => _api = api;
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result)
            {
                if (result.HasChildren) return;
                if (result.TestStatus == TestStatus.Passed) _passed++;
                else if (result.TestStatus == TestStatus.Skipped) _skipped++;
                else _failed.Add($"FAIL {result.FullName}: {result.Message}\n{result.StackTrace}");
            }
            public void RunFinished(ITestResultAdaptor result)
            {
                var sb = new StringBuilder();
                sb.AppendLine($"STATUS={result.ResultState} PASSED={_passed} FAILED={_failed.Count} SKIPPED={_skipped}");
                foreach (var f in _failed) sb.AppendLine(f);
                File.WriteAllText(TestOut, sb.ToString());
                _api.UnregisterCallbacks(this);
                UnityEngine.Object.DestroyImmediate(_api);
                if (_chainPlayAfterTests)
                {
                    _chainPlayAfterTests = false;
                    EditorApplication.delayCall += StartPlayVerify;
                }
            }
        }

        static void StartPlayVerify()
        {
            File.WriteAllText(PlayOut, "STARTING\n");
            SessionState.SetString(PlayKey + ".Scene", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetBool(PlayKey + ".Entrance", Preferences.EntranceAnimation);
            SessionState.SetBool(PlayKey, true);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/01scene/HoleOut.unity");
            EditorApplication.EnterPlaymode();
        }

        static void OnPlayModeChanged(PlayModeStateChange mode)
        {
            if (!SessionState.GetBool(PlayKey, false)) return;
            if (mode == PlayModeStateChange.EnteredPlayMode)
            {
                _playSteps = VerifyInPlayMode();
                _playDeadline = EditorApplication.timeSinceStartup + 45;
                EditorApplication.update += TickPlay;
            }
            else if (mode == PlayModeStateChange.EnteredEditMode)
            {
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SessionState.GetString(PlayKey + ".Scene", ""));
                Preferences.EntranceAnimation = SessionState.GetBool(PlayKey + ".Entrance", true);
                SessionState.EraseBool(PlayKey);
            }
        }

        static void TickPlay()
        {
            try
            {
                if (EditorApplication.timeSinceStartup >= _playDeadline) throw new Exception("PlayMode verification timed out");
                if (_playSteps.MoveNext()) return;
                File.AppendAllText(PlayOut, "PLAY_VERIFY=PASS\n");
            }
            catch (Exception e)
            {
                File.AppendAllText(PlayOut, "PLAY_VERIFY=FAIL\n" + e + "\n");
            }
            EditorApplication.update -= TickPlay;
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator VerifyInPlayMode()
        {
            var keys = Enum.GetValues(typeof(BlockMechanic)).Cast<BlockMechanic>().Select(m => "HoleOut.MechanicAnnounced." + m).ToArray();
            var saved = keys.ToDictionary(k => k, k => (PlayerPrefs.HasKey(k), PlayerPrefs.GetInt(k)));
            try
            {
                Preferences.EntranceAnimation = false;
                MechanicIntro.ResetAll();

                GameController ctrl = null;
                for (int f = 0; f < 120 && ctrl == null; f++)
                {
                    ctrl = UnityEngine.Object.FindFirstObjectByType<GameController>();
                    yield return null;
                }
                Require(ctrl != null, "GameController not found in HoleOut scene");
                var hud = Field<GameHud>(ctrl, "_hud");
                var view = Field<GameView>(ctrl, "_view");
                var intro = Field<MechanicIntro>(ctrl, "_mechanicIntro");
                var timer = Field<LevelTimer>(ctrl, "_timer");
                Require(hud != null && intro != null && timer != null, "Missing HUD/MechanicIntro/Timer");

                // 1) Verify L01 time limit
                ctrl.LoadLevel(0);
                yield return null;
                LogPlay($"L01 loaded: timeLimit={ctrl.CurrentLevel.timeLimit}s timer={timer.Remaining:F1}s");
                Require(Mathf.Abs(timer.Remaining - 60f) < 0.5f, $"Expected L01 timer 60s, got {timer.Remaining}");

                // 2) Verify Level 11 (Ice Intro)
                MechanicIntro.ResetAll();
                ctrl.LoadLevel(10);
                view = Field<GameView>(ctrl, "_view");
                LogPlay($"L11 loaded: {ctrl.CurrentLevel.name}, timer={timer.Remaining:F1}s");
                Require(ctrl.CurrentLevel.data.levelId == "holeout-p12-frog", "L11 is not holeout-p12-frog");
                Require(Mathf.Abs(timer.Remaining - ctrl.CurrentLevel.timeLimit) < 0.5f, "L11 timer mismatch");

                yield return WaitAndClickShowcase(hud, "L11 Ice ShowcasePopup");

                for (int f = 0; f < 180 && Field<object>(intro, "_step").ToString() != "Guide"; f++) yield return null;
                Require(Field<object>(intro, "_step").ToString() == "Guide", "L11 MechanicIntro did not enter Guide step");
                int guideBlock = Field<int>(intro, "_guideBlockId");
                var guideDoor = Field<GateSide?>(intro, "_guideDoor");
                bool moveToClear = Field<bool>(intro, "_guideMoveToClear");
                LogPlay($"L11 Ice Guide active: block={guideBlock}, door={guideDoor}, moveToClear={moveToClear}");
                Require(guideBlock == 0 && guideDoor == GateSide.Top && !moveToClear,
                    $"Unexpected L11 guide: block={guideBlock}, door={guideDoor}, moveToClear={moveToClear}");

                var sim = ctrl.Simulation;
                Require(!sim.BeginDrag(3), "Frozen block 3 should not be draggable before exits");
                ExitBlockInSim(sim, view, 0, new[] { new GridPoint(4, 0) }, GateSide.Top);
                yield return null;
                LogPlay($"L11 after Exit #1 (b0): b3.ice={sim.Board.Find(3).ice}, introStep={Field<object>(intro, "_step")}, announced={MechanicIntro.Announced(BlockMechanic.Ice)}");
                Require(sim.Board.Find(3).ice == 2, "Expected b3 ice=2 after 1st exit");
                Require(MechanicIntro.Announced(BlockMechanic.Ice), "Ice intro should mark announced after cracking ice");
                Require(Field<object>(intro, "_step").ToString() == "WatchResult", "Expected WatchResult after cracking ice");

                ExitBlockInSim(sim, view, 8, Array.Empty<GridPoint>(), GateSide.Bottom);
                yield return null;
                Require(sim.Board.Find(3).ice == 1, "Expected b3 ice=1 after 2nd exit");

                ExitBlockInSim(sim, view, 1, Array.Empty<GridPoint>(), GateSide.Left);
                yield return null;
                Require(sim.Board.Find(3).ice == 0 && !sim.Board.Find(3).Frozen, "Expected b3 thawed after 3rd exit");

                ExitBlockInSim(sim, view, 3, new[] { new GridPoint(2, 0) }, GateSide.Top);
                yield return null;
                Require(sim.Board.Find(3) == null, "Thawed block 3 should exit cleanly");
                Require(sim.Status == GameStatus.Playing, $"Expected Playing after thawed exit, got {sim.Status}");
                LogPlay($"L11 Ice intro & continuation PASSED! Remaining blocks={sim.Board.Blocks.Count}, status={sim.Status}");

                // 3) Verify Level 12 (Axis Intro)
                ctrl.LoadLevel(11);
                view = Field<GameView>(ctrl, "_view");
                LogPlay($"L12 loaded: {ctrl.CurrentLevel.name}, timer={timer.Remaining:F1}s");
                yield return WaitAndClickShowcase(hud, "L12 Axis ShowcasePopup");
                for (int f = 0; f < 180 && Field<object>(intro, "_step").ToString() != "Guide"; f++) yield return null;
                Require(Field<object>(intro, "_step").ToString() == "Guide", "L12 MechanicIntro did not enter Guide step");
                int g12 = Field<int>(intro, "_guideBlockId");
                var d12 = Field<GateSide?>(intro, "_guideDoor");
                var p12 = Field<List<GridPoint>>(intro, "_path");
                LogPlay($"L12 Axis Guide active: block={g12}, door={d12}, pathLen={p12.Count}");
                Require(g12 == 0 && d12 == GateSide.Top && p12.Count == 2, "L12 Axis guide should slide b0 2 cells up to Top");
                ExitBlockInSim(ctrl.Simulation, view, 0, new[] { new GridPoint(5, 1), new GridPoint(5, 0) }, GateSide.Top);
                yield return null;
                Require(MechanicIntro.Announced(BlockMechanic.Axis) && !intro.Active, "L12 Axis intro should complete after sliding b0");
                LogPlay("L12 Axis intro PASSED!");

                // 4) Verify Level 21 (Mystery Intro)
                ctrl.LoadLevel(20);
                view = Field<GameView>(ctrl, "_view");
                LogPlay($"L21 loaded: {ctrl.CurrentLevel.name}, timer={timer.Remaining:F1}s");
                Require(ctrl.Simulation.Board.Find(7).mystery, "L21 block 7 must remain mystery at spawn!");
                yield return WaitAndClickShowcase(hud, "L21 Mystery ShowcasePopup");
                for (int f = 0; f < 180 && Field<object>(intro, "_step").ToString() != "Guide"; f++) yield return null;
                Require(Field<object>(intro, "_step").ToString() == "Guide", "L21 MechanicIntro did not enter Guide step");
                int g21 = Field<int>(intro, "_guideBlockId");
                var d21 = Field<GateSide?>(intro, "_guideDoor");
                LogPlay($"L21 Mystery Guide active: block={g21}, door={d21}");
                Require(g21 == 0 && d21 == GateSide.Top, "L21 Mystery guide should exit b0 Top");
                ExitBlockInSim(ctrl.Simulation, view, 0, Array.Empty<GridPoint>(), GateSide.Top);
                yield return null;
                Require(!ctrl.Simulation.Board.Find(7).mystery, "L21 block 7 should reveal immediately after b0 exits");
                Require(MechanicIntro.Announced(BlockMechanic.Mystery), "L21 Mystery intro should mark announced");
                Require(Field<object>(intro, "_step").ToString() == "WatchResult", "L21 should show WatchResult ('Color revealed!')");
                LogPlay("L21 Mystery intro PASSED!");
            }
            finally
            {
                foreach (var k in keys)
                    if (saved[k].Item1) PlayerPrefs.SetInt(k, saved[k].Item2);
                    else PlayerPrefs.DeleteKey(k);
                PlayerPrefs.Save();
            }
        }

        static IEnumerator WaitAndClickShowcase(GameHud hud, string label)
        {
            object showcaseWrap = Field<object>(hud, "_showcase");
            ShowcasePopup popup = null;
            for (int f = 0; f < 180; f++)
            {
                popup = (ShowcasePopup)showcaseWrap.GetType().GetProperty("Instance", Flags).GetValue(showcaseWrap);
                if (popup != null && popup.Visible) break;
                yield return null;
            }
            Require(popup != null && popup.Visible, $"{label} did not appear");
            object primary = Field<object>(popup, "_primary");
            object onClick = primary.GetType().GetProperty("onClick", Flags).GetValue(primary);
            onClick.GetType().GetMethod("Invoke", Type.EmptyTypes).Invoke(onClick, null);
            yield return null;
            Require(!popup.Visible, $"{label} did not close after Continue");
            LogPlay($"{label} shown and dismissed cleanly.");
        }

        static void ExitBlockInSim(GameSimulation sim, GameView view, int id, GridPoint[] path, GateSide door)
        {
            var b = sim.Board.Find(id);
            Require(b != null, $"Block {id} not on board");
            foreach (var p in path)
            {
                Require(sim.BeginDrag(id), $"BeginDrag({id}) failed");
                for (int k = 0; k < 20; k++)
                {
                    var r = sim.DragTo(p.x, p.y);
                    if (Math.Abs(r.X - p.x) < 1e-3 && Math.Abs(r.Y - p.y) < 1e-3) break;
                }
                sim.EndDrag();
                Require(b.gx == p.x && b.gy == p.y, $"Block {id} failed to reach {p}");
            }
            Require(sim.BeginDrag(id), $"BeginDrag({id}) for exit failed");
            double ex = b.gx, ey = b.gy;
            if (door == GateSide.Top) ey = -1;
            else if (door == GateSide.Bottom) ey = sim.Board.Height - b.h + 1;
            else if (door == GateSide.Left) ex = -1;
            else ex = sim.Board.Width - b.w + 1;
            sim.DragTo(ex, ey);
            sim.EndDrag();
            var exitRes = sim.LastRelease;
            Require(sim.Board.Find(id) == null, $"Block {id} failed to exit through {door}");
            view?.NoteLaunch(b, exitRes);
        }

        static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, Flags).GetValue(target);
        static void Require(bool cond, string msg) { if (!cond) throw new Exception(msg); }
        static void LogPlay(string line) => File.AppendAllText(PlayOut, line + "\n");

        public static string RunApply()
        {
            var log = new StringBuilder();
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>(CampaignPath);
            if (!campaign) throw new Exception("Missing HoleOutCampaign.asset");

            var byId = campaign.levels.ToDictionary(l => l.data.levelId, l => l);

            ApplyLayout(log, byId["holeout-p12-frog"], "6x5 center-bar ice-intro", l =>
            {
                Set(l, 0, 4, 1); Set(l, 1, 0, 0); Set(l, 2, 0, 3); Set(l, 3, 2, 1); Set(l, 4, 2, 3);
                Set(l, 5, 0, 3); Set(l, 6, 2, 4); Set(l, 7, 3, 3); Set(l, 8, 4, 2); Set(l, 9, 3, 4);
                l.gates = new List<GateData>
                {
                    new GateData { color = "L", side = GateSide.Bottom, start = 3, len = 3 },
                    new GateData { color = "G", side = GateSide.Left, start = 0, len = 3 },
                    new GateData { color = "Y", side = GateSide.Top, start = 2, len = 2 },
                    new GateData { color = "K", side = GateSide.Top, start = 4, len = 2 },
                    new GateData { color = "D", side = GateSide.Top, start = 0, len = 1 },
                    new GateData { color = "W", side = GateSide.Right, start = 4, len = 1 },
                    new GateData { color = "B", side = GateSide.Right, start = 3, len = 1 },
                    new GateData { color = "R", side = GateSide.Left, start = 3, len = 1 },
                };
            }, new[] { 0, 8, 1, 3, 2, 4, 5, 6, 7, 9 });

            ApplyLayout(log, byId["holeout-p14-fish"], "6x4 axis-intro", l =>
            {
                Set(l, 0, 5, 2); Set(l, 1, 0, 1); Set(l, 2, 2, 1); Set(l, 3, 0, 3);
                Set(l, 4, 1, 3); Set(l, 5, 2, 3); Set(l, 6, 0, 0); Set(l, 7, 1, 0);
            }, new[] { 0, 2, 1, 3, 4, 5, 6, 7 });

            ApplyLayout(log, byId["holeout-p17-snail"], "6x5 ice-2", l =>
            {
                l.waves[0].blocks.Find(b => b.id == 2).ice = 2;
                Set(l, 0, 4, 0); Set(l, 1, 0, 0);
                l.gates = new List<GateData>
                {
                    new GateData { color = "B", side = GateSide.Top, start = 0, len = 3 },
                    new GateData { color = "Y", side = GateSide.Top, start = 3, len = 3 },
                    new GateData { color = "Q", side = GateSide.Right, start = 3, len = 2 },
                    new GateData { color = "P", side = GateSide.Bottom, start = 2, len = 2 },
                    new GateData { color = "K", side = GateSide.Right, start = 0, len = 1 },
                    new GateData { color = "L", side = GateSide.Left, start = 1, len = 1 },
                    new GateData { color = "G", side = GateSide.Left, start = 0, len = 1 },
                    new GateData { color = "D", side = GateSide.Right, start = 1, len = 1 },
                };
            }, new[] { 0, 1, 2, 3, 4, 9, 5, 6, 7, 8 });

            ApplyLayout(log, byId["holeout-p29-crayons"], "5x5 center-pillar mystery-intro", l =>
            {
                Set(l, 0, 1, 0); Set(l, 1, 3, 0); Set(l, 2, 0, 3); Set(l, 3, 3, 2);
                Set(l, 4, 0, 2); Set(l, 5, 3, 1); Set(l, 6, 0, 0); Set(l, 7, 2, 1);
                l.gates = new List<GateData>
                {
                    new GateData { color = "R", side = GateSide.Bottom, start = 3, len = 2 },
                    new GateData { color = "W", side = GateSide.Top, start = 3, len = 2 },
                    new GateData { color = "T", side = GateSide.Top, start = 1, len = 2 },
                    new GateData { color = "G", side = GateSide.Bottom, start = 0, len = 2 },
                    new GateData { color = "Y", side = GateSide.Right, start = 2, len = 2 },
                    new GateData { color = "D", side = GateSide.Left, start = 0, len = 1 },
                    new GateData { color = "P", side = GateSide.Top, start = 0, len = 1 },
                    new GateData { color = "L", side = GateSide.Right, start = 1, len = 1 },
                };
            }, new[] { 0, 1, 2, 3, 4, 5, 6, 7 });

            ApplyLayout(log, byId["holeout-p32-gift"], "5x6 corners mystery-2", l =>
            {
                Set(l, 7, 2, 5);
            }, new[] { 0, 1, 2, 3, 4, 6, 5, 7, 8, 9 });

            ApplyLayout(log, byId["holeout-p36-balloons"], "6x5 axis-slide", l =>
            {
                l.gates.Find(g => g.color == "G").side = GateSide.Right;
            }, new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 });

            ApplyLayout(log, byId["holeout-p42-whale"], "7x4 axis-slide", l =>
            {
                l.gates = new List<GateData>
                {
                    new GateData { color = "L", side = GateSide.Bottom, start = 3, len = 3 },
                    new GateData { color = "W", side = GateSide.Top, start = 1, len = 2 },
                    new GateData { color = "A", side = GateSide.Bottom, start = 0, len = 2 },
                    new GateData { color = "D", side = GateSide.Left, start = 1, len = 1 },
                    new GateData { color = "Q", side = GateSide.Left, start = 3, len = 1 },
                    new GateData { color = "I", side = GateSide.Bottom, start = 2, len = 1 },
                };
            }, new[] { 0, 1, 2, 3, 4, 5, 6, 8, 7, 9 });

            ApplyLayout(log, byId["holeout-p52-mushroom"], "6x5 corners mystery-2", l =>
            {
                Set(l, 2, 4, 0); Set(l, 9, 5, 3);
            }, new[] { 9, 3, 0, 1, 2, 4, 5, 6, 7, 8 });

            ApplyLayout(log, byId["holeout-p39-star"], "6x4 top-arch mystery-2", l =>
            {
                var b0 = l.waves[0].blocks.Find(b => b.id == 0);
                b0.capacity = 160; b0.w = 2; b0.h = 1; b0.shape = BlockShape.Rectangle; b0.rotation = 0; b0.gx = 4; b0.gy = 2;
                var b1 = l.waves[0].blocks.Find(b => b.id == 1);
                b1.rotation = 3; b1.gx = 2; b1.gy = 1;
                Set(l, 2, 1, 0); Set(l, 3, 4, 1); Set(l, 4, 0, 3); Set(l, 5, 0, 1);
                l.waves[0].blocks.RemoveAll(b => b.id >= 6);
                l.waves[0].blocks.Add(new BlockData { id = 6, gx = 1, gy = 3, w = 2, h = 1, shape = BlockShape.Rectangle, color = "A", capacity = 120 });
                l.waves[0].blocks.Add(new BlockData { id = 7, gx = 4, gy = 0, w = 1, h = 1, shape = BlockShape.Rectangle, color = "A", capacity = 96 });
                l.waves[0].blocks.Add(new BlockData { id = 8, gx = 3, gy = 3, w = 1, h = 1, shape = BlockShape.Rectangle, color = "A", capacity = 70 });
                l.gates = new List<GateData>
                {
                    new GateData { color = "Y", side = GateSide.Left, start = 1, len = 3 },
                    new GateData { color = "A", side = GateSide.Bottom, start = 4, len = 2 },
                    new GateData { color = "O", side = GateSide.Top, start = 1, len = 2 },
                    new GateData { color = "W", side = GateSide.Bottom, start = 1, len = 2 },
                    new GateData { color = "D", side = GateSide.Right, start = 3, len = 1 },
                };
            }, new[] { 0, 8, 6, 7, 1, 2, 3, 4, 5 });

            for (int i = 0; i < campaign.levels.Count; i++)
            {
                var so = campaign.levels[i];
                int levelNum = i + 1;
                var serial = SolutionReplayer.Run(so.data, so.solution, 1 / 30.0, 1);
                if (!serial.Success) throw new Exception($"Replay failed on L{levelNum} {so.name}: {serial}");
                double fastPlay = MeasureOverlappedPlay(so.data, so.solution, 0.75, 1.0, 1.2);
                int limit = ComputeTimeLimit(levelNum, so.targetTier, fastPlay, serial.SimTime);
                so.timeLimit = limit;
                EditorUtility.SetDirty(so);
                log.AppendLine($"[TimeLimit] L{levelNum:D2} {so.name,-27} tier={so.targetTier,-8} serial={serial.SimTime:F1}s fast={fastPlay:F1}s => {limit}s ({limit / 60}:{limit % 60:00})");
            }

            AssetDatabase.SaveAssets();
            log.AppendLine("APPLY_OK");
            Debug.Log("[TempVerifyRunner] Apply done.");
            return log.ToString();
        }

        static void ApplyLayout(StringBuilder log, LevelSO so, string tag, Action<LevelData> mutate, int[] order)
        {
            var level = JsonUtility.FromJson<LevelData>(JsonUtility.ToJson(so.data));
            mutate(level);

            var errors = LevelValidator.Validate(level);
            if (errors.Count > 0) throw new Exception($"{so.name} validation failed: {string.Join("; ", errors)}");

            var built = SolutionBuilder.Build(level, order);
            if (!built.Success) throw new Exception($"{so.name} build failed: {built.Error}");
            var solution = built.Solution;
            solution.levelId = level.levelId;
            solution.verifiedMode = level.displayMode;
            solution.seed = 1;
            solution.dataVersion = LevelImporter.DataVersion(level);

            foreach (var (dt, seed) in Checks)
            {
                var r = SolutionReplayer.Run(level, solution, dt, seed);
                if (!r.Success) throw new Exception($"{so.name} replay failed (seed={seed}, dt={dt}): {r}");
            }

            var report = DifficultyAnalyzer.Analyze(level, solution, new DifficultyOptions());
            if (!report.solvable || !report.robust || !report.boardAnalyzed)
                throw new Exception($"{so.name} analysis not robust: solvable={report.solvable}, robust={report.robust}, board={report.boardAnalyzed} ({report.boardError})");

            so.data = level;
            so.solution = solution;
            so.lastReport = report;
            so.lastReportVersion = solution.dataVersion;
            so.lastReplay = $"4/4 replay checks passed ({tag})";
            EditorUtility.SetDirty(so);
            log.AppendLine($"[Layout] {so.name,-24} steps={solution.steps.Count} moves={solution.steps.Count(s => s.kind == SolutionStepKind.Move)} rw={report.RandomWinRate * 100:F1}% robust={report.robust}");
        }

        static void Set(LevelData l, int id, int gx, int gy)
        {
            var b = l.waves[0].blocks.Find(x => x.id == id);
            b.gx = gx; b.gy = gy;
        }

        static int ComputeTimeLimit(int levelNum, string tier, double fastPlay, double serialSim)
        {
            if (levelNum == 1) return 60;
            double mult, extra, serialFloor;
            switch (tier)
            {
                case "Dễ": mult = 1.60; extra = 10; serialFloor = 1.05; break;
                case "Khó": mult = 1.44; extra = 6; serialFloor = 0.90; break;
                case "Rất khó": mult = 1.38; extra = 5; serialFloor = 0.85; break;
                default: mult = 1.50; extra = 8; serialFloor = 0.95; break;
            }
            double progFactor = 1.06 - 0.12 * ((levelNum - 1) / 39.0);
            double introGrace = (levelNum == 11 || levelNum == 12 || levelNum == 21) ? 15.0 : 0.0;
            double raw = Math.Max(fastPlay * mult * progFactor + extra + introGrace, serialSim * serialFloor + introGrace);
            int rounded = (int)(Math.Round(raw / 5.0) * 5);
            return Mathf.Clamp(rounded, 60, 180);
        }

        static double MeasureOverlappedPlay(LevelData level, LevelSolution sol, double moveSec, double exitSec, double waveDelay)
        {
            var sim = new GameSimulation(level, 1) { WaveDelay = waveDelay };
            const double dt = 1.0 / 30.0;
            for (int i = 0; i < sol.steps.Count; i++)
            {
                var step = sol.steps[i];
                while (sim.WaitingForWave && sim.Status == GameStatus.Playing) sim.Step(dt);
                var b = sim.Board.Find(step.block);
                if (b == null) break;

                if (step.kind == SolutionStepKind.Move)
                {
                    StepTime(sim, moveSec, dt);
                    foreach (var p in step.path)
                    {
                        sim.BeginDrag(b.id);
                        for (int k = 0; k < 20; k++) { var r = sim.DragTo(p.x, p.y); if (Math.Abs(r.X - p.x) < 1e-3 && Math.Abs(r.Y - p.y) < 1e-3) break; }
                        sim.EndDrag();
                    }
                    continue;
                }

                StepTime(sim, exitSec + step.path.Count * 0.15, dt);
                int guard = 0;
                while (sim.Dock.IsFull && sim.Status == GameStatus.Playing && guard++ < 3000) sim.Step(dt);

                foreach (var p in step.path)
                {
                    sim.BeginDrag(b.id);
                    for (int k = 0; k < 20; k++) { var r = sim.DragTo(p.x, p.y); if (Math.Abs(r.X - p.x) < 1e-3 && Math.Abs(r.Y - p.y) < 1e-3) break; }
                    sim.EndDrag();
                }
                sim.BeginDrag(b.id);
                double ex = b.gx, ey = b.gy;
                if (step.door == GateSide.Top) ey = -1;
                else if (step.door == GateSide.Bottom) ey = sim.Board.Height - b.h + 1;
                else if (step.door == GateSide.Left) ex = -1;
                else ex = sim.Board.Width - b.w + 1;
                sim.DragTo(ex, ey);
                if (sim.DraggingBlockId == b.id) sim.EndDrag();
            }
            int endGuard = 0;
            while (sim.Status == GameStatus.Playing && endGuard++ < 6000) sim.Step(dt);
            return sim.Time;
        }

        static void StepTime(GameSimulation sim, double seconds, double dt)
        {
            int steps = Math.Max(1, (int)Math.Round(seconds / dt));
            for (int k = 0; k < steps && sim.Status == GameStatus.Playing; k++) sim.Step(dt);
        }
    }
}
