using System;
using System.Collections.Generic;
using System.IO;

// Some published scenarios use ordinary music and effect names for recorded text.
// Each entry identifies the event, the track as referenced by that event, and the text it covers.
public sealed class ScenarioRecording
{
    private static readonly Dictionary<string, Dictionary<string, ScenarioRecording>> Scenarios =
        new Dictionary<string, Dictionary<string, ScenarioRecording>>(StringComparer.OrdinalIgnoreCase);

    public string Overlay { get; }
    private readonly string clip;
    private readonly string[] languages;
    private readonly string[] englishCopies;

    private ScenarioRecording(string clip, string overlay, string languages, string englishCopies)
    {
        this.clip = clip;
        Overlay = overlay;
        this.languages = languages.Split(' ');
        this.englishCopies = englishCopies.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
    }

    static ScenarioRecording()
    {
        Add("A_Glimpse_of_the_Past", "English Polish Russian", "", @"
EventStartUI|Opening.ogg|UIScenarioTxt
EventDestroyPairUI|Ending.ogg|UIEndTxt
EventTakeDaggerUI|TakeBlade.ogg|UIEndTakeBladeTxt
EventInvestigatorDied|Died.ogg|UIDiedTxt
EventCreatureDefeated|GirlDied.ogg|UIKilledCreatureTxt");

        // Several translated packages ship byte-identical copies of the English recording.
        Add("ChapelDownManor", "English Portuguese", "Chinese", @"
EventQIntroduction|part1.ogg|UIIntroductionText1
UIIntroductionContinueText1|part2.ogg|UIIntroductionText2
EventEndScenarioWin|fullwin.ogg|UIEpilogueEndWinText
EventEndScenarioFailInvestigatorDead|faildeath.ogg|UIEpilogueDeadInvestigatorText
EventEndScenarioTimeIsUp|failtime.ogg|UIEpilogueTimeIsUpText");

        Add("CrimsonAlly", "English Spanish", "", @"
EventStartIntroductionDisplay|crimsonintro.ogg|UIIntroductionText
EventEpilogueAllCrimes|crimsonallcrimes.ogg|UIEpilogueAllCrimesTxt
EventEpilogueFullVictory|crimsonfullvictory.ogg|UIEpilogueFullVictoryTxt
EventEpilogueInvestigatorDied|crimsoninvestigatordied.ogg|UIEpilogueInvestigatorDeadTxt
EventEpiloguePartialVictory|crimsonpartial.ogg|UIEpiloguePartialVictoryTxt
EventEpiloguePriestEscapes|crimsonpriestescape.ogg|UIEpiloguePriestEscapesTxt");

        Add("DisturbanceAtTheDocks", "English Portuguese Spanish", "Chinese", @"
EventQIntroduction|Intro.ogg|UIIntroductionText
EventEndUISuccess|fullwin.ogg|UIEndTextSuccess
EventEndUIInvestigatorDies|death.ogg|UIEndTextInvestigatorDies
EventEndUIMonsterInTown|lose.ogg|UIEndTextDemontownSquare");
        Add("DisturbanceAtTheDocks", "English Portuguese", "Chinese Spanish", @"
EventEndUIHarbormasterLives|AlmostFull.ogg|UIEndTextAlmostSucces");

        const string MirrorScenes = @"
EventStartIntroductionDisplay|Part1.ogg|UIIntroductionText
EventStartIntroduction2Display|Part2.ogg|UIIntroduction2Text
EventEpilogueWin|Victory.ogg|UIEpilogueWinText
EventEpilogueFail|RunAway.ogg|UIEpilogueFailText
EventEpilogueOutOfTime|OutOfTime.ogg|UIEpilogueOutOfTimeText
EventEpilogueInvDead|Died.ogg|UIEpilogueInvDeadText";
        Add("EyesBehindTheMirror", "English Polish", "", MirrorScenes);
        Add("ReturnToTheMirror", "English Polish", "", MirrorScenes);

        Add("HauntedLegacy", "English", "", @"
EventStartIntroductionDisplay|HLintro.ogg|UIIntroductionText
EventStartIntroduction2Display|HLintro2.ogg|UIIntroduction2Text");

        Add("LastTrainToArkham", "English", "", @"
EventStartIntroductionDisplay|intro.ogg|UIIntroductionText
EventEpilogueInvDeadBig|badending.ogg|UIEpilogueInvDeadBigText");

        Add("SmugglersPoint", "English Spanish", "Chinese", @"
EventStartIntroductionDisplay|intro.ogg|UIIntroductionText
EventEpilogueFullVictory|Full_win.ogg|UIEpilogueFullWinTxt
EventEpilogueInvestigatorDied|inv_dead.ogg|UIEpilogueInvestigatorDeadTxt
EventEpilogueMissingEvidenceExplode|miss_evid_explode.ogg|UIEpilogueMissingEvidenceExplodeTxt
EventEpilogueMissingEvidenceNoExplode|evidence_no_explode.ogg|UIEpilogueMissingEvidenceNoExplodeTxt
EventEpilogueMissedBoatExplode|missed_boat_Explode.ogg|UIEpilogueMissedBoatExplodeTxt
EventEpilogueMissedBoatNoExplode|missed_boat_no_explode.ogg|UIEpilogueMissedBoatNoExplodeTxt
EventEpilogueDogOnBoat|dog_on_boat.ogg|UIEpilogueDogOnBoatTxt
EventEpiloguePartialVictory|partial_victory.ogg|UIEpiloguePartialVictoryTxt");

        Add("Stressandstrain", "English Portuguese", "", @"
EventStartGame|StressandStrainIntro.ogg|UISplashScreenText");

        Add("TheExperiment", "English", "", @"
EventSplashStart|Intro1.ogg|UITextIntro
UITextIntro|Intro2.ogg|UITextIntro2
UITextIntro2|Intro3.ogg|UITextIntro3");

        Add("TheUnspeakableOne", "English", "", @"
EventIntro|Intro.ogg|UIIntroText");

        Add("StrainOnReality", "English Polish Spanish", "", @"
EventA_Intro_1|part1.ogg|UIIntro_Text1
EventA_Intro_2|part2.ogg|UIIntro_Text2
EventSecondInvestigatorsUI|part3.ogg|UIIntro_Text_SecondInvest");

        Add("Possessed", "English Italian Spanish", "", @"
EventStartIntroductionDisplay|Opening.ogg|UIIntroductionText
UIIntroductionText|Opening.ogg|UIIntroductionText
EventEndScenarioWin|goodending.ogg|UIEpilogueWinText
EventEndScenarioInvDeadNoOlkoth|investigatordied.ogg|UIEpilogueDeadInvNoOlkothText
EventEndScenarioInvDeadOlkoth|investigatordied2.ogg|UIEpilogueDeadInvOlkothText");
    }

    private static void Add(string scenario, string languages, string englishCopies, string scenes)
    {
        if (!Scenarios.TryGetValue(scenario, out var events))
        {
            events = new Dictionary<string, ScenarioRecording>(StringComparer.OrdinalIgnoreCase);
            Scenarios.Add(scenario, events);
        }

        foreach (string scene in scenes.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] fields = scene.Split('|');
            events.Add(fields[0], new ScenarioRecording(fields[1], fields[2], languages, englishCopies));
        }
    }

    public static bool TryFind(string questPath, string eventName, string file, out ScenarioRecording recording)
    {
        recording = null;
        string folder = Path.GetDirectoryName(questPath);
        if (!Scenarios.TryGetValue(Path.GetFileNameWithoutExtension(folder), out var events)
            || !events.TryGetValue(eventName, out var match)
            || !string.Equals(match.clip, file, StringComparison.OrdinalIgnoreCase)) return false;

        recording = match;
        return true;
    }

    public string ResolveFile(string scenarioFolder, string defaultFile, string language, out bool hasRecordedSpeech)
    {
        string localized = Quest.FindLocalisedMultimediaFile(clip, scenarioFolder, language, null, false);
        hasRecordedSpeech = File.Exists(localized)
            && string.Equals(language, LanguageOf(scenarioFolder, localized), StringComparison.OrdinalIgnoreCase);
        if (hasRecordedSpeech) return localized;

        // Some editions put background music at the same path where another edition has speech.
        return LanguageOf(scenarioFolder, defaultFile) == null ? defaultFile : string.Empty;
    }

    private string LanguageOf(string scenarioFolder, string file)
    {
        string folder = Path.GetDirectoryName(file);
        if (string.Equals(folder, scenarioFolder, StringComparison.OrdinalIgnoreCase)) return "English";

        string language = Path.GetFileName(folder);
        if (Array.Exists(englishCopies, copy => string.Equals(copy, language, StringComparison.OrdinalIgnoreCase)))
            return "English";

        return Array.Find(languages, available => string.Equals(available, language, StringComparison.OrdinalIgnoreCase));
    }
}
