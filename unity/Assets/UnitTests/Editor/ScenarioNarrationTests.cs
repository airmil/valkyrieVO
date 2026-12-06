using Assets.Scripts.Content;
using NUnit.Framework;
using System;
using System.IO;
using ValkyrieTools;

namespace Valkyrie.UnitTests
{
    public class ScenarioNarrationTests
    {
        [TestCase("", "", true, ScenarioNarration.Style.Neutral)]
        [TestCase("", "Off", false, ScenarioNarration.Style.Neutral)]
        [TestCase("", "Suspense", true, ScenarioNarration.Style.Suspense)]
        [TestCase("False", "Dramatic", false, ScenarioNarration.Style.Dramatic)]
        [TestCase("True", "Off", true, ScenarioNarration.Style.Neutral)]
        public void VoiceTogglePreservesStyle(string enabled, string style, bool expectedEnabled,
            ScenarioNarration.Style expectedStyle)
        {
            var config = new IniData();
            config.Add("UserConfig", "narrationEnabled", enabled);
            config.Add("UserConfig", ScenarioNarration.ConfigKey, style);

            Assert.AreEqual(expectedEnabled, ScenarioNarration.IsEnabled(config));
            Assert.AreEqual(expectedStyle, ScenarioNarration.GetStyle(config));
        }

        [TestCase("part1.ogg", true)]
        [TestCase("Spanish/part2.ogg", true)]
        [TestCase("Polish/part3.ogg", true)]
        [TestCase("French/part1.ogg", false)]
        [TestCase("Portuguese/part2.ogg", false)]
        [TestCase("Atmo1.ogg", false)]
        public void StrainPrologueUsesOnlyKnownRecordedTracks(string track, bool expected)
        {
            const string root = "scenarios/StrainOnReality.valkyrie";
            Assert.AreEqual(expected, ScenarioNarration.IsRecordedIntroTrack(
                root + "/quest.ini", root + "/" + track));
            Assert.IsFalse(ScenarioNarration.IsRecordedIntroTrack(
                "scenarios/Other/quest.ini", "scenarios/Other/" + track));
        }

        [TestCase("UIEND.uitext.ogg", true)]
        [TestCase("EventStart.text.wav", true)]
        [TestCase("Prologue.narration.mp3", true)]
        [TestCase("Prologue_Music.ogg", false)]
        [TestCase("ahem.ogg", false)]
        public void RecordedTrackMatchesAuthoredAudioNames(string track, bool expected)
        {
            Assert.AreEqual(expected, ScenarioNarration.IsRecordedTrack("Other/quest.ini", "Other/" + track));
        }

        [Test]
        public void LegacyIntroMatchesItsOverlayInARenamedPackage()
        {
            const string root = "RenamedScenario";
            var overlays = new[] { "UIIntro_Text1" };
            Assert.IsTrue(ScenarioNarration.IsRecordedTrack(root + "/quest.ini", root + "/part1.ogg", overlays));
            Assert.IsFalse(ScenarioNarration.IsRecordedTrack(root + "/quest.ini", root + "/French/part1.ogg", overlays));
            Assert.IsFalse(ScenarioNarration.IsRecordedTrack(root + "/quest.ini", root + "/part2.ogg", overlays));
        }

        [TestCase("Opening.ogg", "UIIntroductionText")]
        [TestCase("goodending.ogg", "UIEpilogueWinText")]
        [TestCase("investigatordied.ogg", "UIEpilogueDeadInvNoOlkothText")]
        [TestCase("investigatordied2.ogg", "UIEpilogueDeadInvOlkothText")]
        public void PossessedRecordingUsesItsCutsceneOverlay(string file, string overlay)
        {
            const string root = "RenamedScenario";
            foreach (string language in new[] { "English", "Italian", "Spanish" })
            {
                string track = root + "/" + language + "/" + file;
                Assert.IsTrue(ScenarioNarration.IsRecordedTrack(root + "/quest.ini", track, new[] { overlay }));
                Assert.IsFalse(ScenarioNarration.IsRecordedTrack(root + "/quest.ini", track, new[] { "OtherOverlay" }));
            }
        }

        [Test]
        public void PossessedKeepsAmbienceSeparateFromNarration()
        {
            const string root = "Possessed.valkyrie";
            Assert.IsFalse(ScenarioNarration.IsRecordedTrack(root + "/quest.ini", root + "/CreepySuspense.ogg"));
            Assert.IsTrue(ScenarioNarration.IsRecordedTrack(root + "/quest.ini", root + "/English/Opening.ogg"));
        }

        [TestCase("EyesBehindTheMirror", "EventStartIntroductionDisplay", "Part1.ogg", "UIIntroductionText")]
        [TestCase("TheExperiment", "UITextIntro", "Intro2.ogg", "UITextIntro2")]
        [TestCase("SmugglersPoint", "EventEpilogueFullVictory", "Full_win.ogg", "UIEpilogueFullWinTxt")]
        public void RecordedClipMatchesOnlyItsScene(string scenario, string scene, string clip, string overlay)
        {
            string quest = Path.Combine(scenario + ".valkyrie", "quest.ini");
            Assert.IsTrue(ScenarioRecording.TryFind(quest, scene, clip, out var recording));
            Assert.AreEqual(overlay, recording.Overlay);
            Assert.IsFalse(ScenarioRecording.TryFind(quest, "UnrelatedEvent", clip, out _));
            Assert.IsFalse(ScenarioRecording.TryFind(quest, scene, "Prologue_Music.ogg", out _));
            Assert.IsFalse(ScenarioRecording.TryFind("Unrelated/quest.ini", scene, clip, out _));
        }

        [TestCase("Portuguese", "English", "Portuguese", true)]
        [TestCase("Chinese", "Chinese", "", false)]
        [TestCase("French", "English", "", false)]
        [TestCase("French", "French", "French", false)]
        [TestCase("English", "Chinese", "English", true)]
        public void ResolvePrefersMatchingSpeechAndPreservesMusic(
            string textLanguage, string defaultFolder, string expectedFolder, bool recorded)
        {
            var temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var root = Path.Combine(temp, "ChapelDownManor.valkyrie");
            const string clip = "part1.ogg";
            try
            {
                foreach (string language in new[] { "English", "Chinese", "Portuguese", "French" })
                {
                    var folder = Directory.CreateDirectory(Path.Combine(root, language));
                    File.WriteAllText(Path.Combine(folder.FullName, clip), string.Empty);
                }

                Assert.IsTrue(ScenarioRecording.TryFind(Path.Combine(root, "quest.ini"),
                    "EventQIntroduction", clip, out var recording));
                string file = recording.ResolveFile(root, Path.Combine(root, defaultFolder, clip),
                    textLanguage, out bool hasRecordedSpeech);
                Assert.AreEqual(recorded, hasRecordedSpeech);
                Assert.AreEqual(expectedFolder.Length == 0 ? "" : Path.Combine(root, expectedFolder, clip), file);
            }
            finally
            {
                Directory.Delete(temp, true);
            }
        }

        [TestCase("Strength")]
        [TestCase("Agility")]
        [TestCase("Observation")]
        [TestCase("Lore")]
        [TestCase("Influence")]
        [TestCase("Will")]
        public void PrepareTextReadsMansionsStatSymbol(string stat)
        {
            string key = "{" + stat.ToLowerInvariant() + "}";
            string glyph = EventManager.CHARS_MAP["MoM"][key];
            Assert.AreEqual(stat, ScenarioNarration.PrepareText(glyph, "MoM"));
            Assert.AreEqual(stat, ScenarioNarration.PrepareText(key, "MoM"));
        }

        [TestCase("EventSpawnCaretaker", "", true)]
        [TestCase("EventMessage", "A figure spawns in the doorway.", true)]
        [TestCase("EventMessage", "The road leads to Innsmouth.", false)]
        public void SpawnCueRecognizesExplicitSpawn(string eventName, string text, bool expected)
        {
            Assert.AreEqual(expected, ScenarioNarration.HasSpawnCue(eventName, text));
        }

        [Test]
        public void PrepareTextReadsRichScenarioTextWithoutFormatting()
        {
            const string text = "<align=left><font=\"Title\"><size=125%>Prologue</size></font></align><br>"
                + "<i>Look &amp; listen.</i><sprite=0>";
            Assert.AreEqual("Prologue\nLook & listen.", ScenarioNarration.PrepareText(text, "MoM"));
        }
    }
}
