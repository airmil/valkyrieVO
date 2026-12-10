using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Assets.Scripts.Content;
using UnityEngine;
using ValkyrieTools;

public sealed class ScenarioNarration
{
    public enum Style
    {
        Off,
        Neutral,
        Suspense,
        Dramatic
    }

    public const string ConfigKey = "narrationStyle";
    private const string EnabledKey = "narrationEnabled";

    private static readonly Regex Markup = new Regex(
        @"</?(?:b|i|u|s|color|size|material|quad|sprite|align|alpha|cspace|font|font-weight|indent|line-height|margin|mark|mspace|nobr|noparse|pos|rotate|smallcaps|space|strikethrough|sub|sup|voffset|width)(?:[\s=][^<>]*)?>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex LineBreak = new Regex(@"<br\s*/?>", RegexOptions.IgnoreCase);
    private static readonly Regex PrivateUseIcons = new Regex(@"[\uE000-\uF8FF]");
    private static readonly Regex SpawnCue = new Regex(@"\bspawn(?:s|ed|ing)?\b", RegexOptions.IgnoreCase);
    private static readonly string[] MoMStats = { "Strength", "Agility", "Observation", "Lore", "Influence", "Will" };
    private static readonly Regex DescentIcons = new Regex(@"[≥∏∂∞∑≤±]|(?<!\p{L})[πμ](?!\p{L})");

    private readonly Queue<SpeechRequest> pending = new Queue<SpeechRequest>();
    private SpeechRequest current;
    private Process speechProcess;
    private Task inputTask;
    private NeuralNarration neural;
    private AndroidJavaObject androidSpeech;

    private static bool SupportsWindowsSpeech => Application.platform == RuntimePlatform.WindowsPlayer
        || Application.platform == RuntimePlatform.WindowsEditor;

    public static bool IsLinux => Application.platform == RuntimePlatform.LinuxPlayer
        || Application.platform == RuntimePlatform.LinuxEditor;

    private static bool IsMac => Application.platform == RuntimePlatform.OSXPlayer
        || Application.platform == RuntimePlatform.OSXEditor;

    private static bool IsAndroid => Application.platform == RuntimePlatform.Android;

    public static bool IsSupported => SupportsWindowsSpeech || IsLinux || IsMac || IsAndroid;

    public static bool IsEnabled(IniData config)
    {
        string value = config.Get("UserConfig", EnabledKey);
        return bool.TryParse(value, out bool enabled)
            ? enabled
            : config.Get("UserConfig", ConfigKey) != nameof(Style.Off);
    }

    public static Style GetStyle(IniData config)
    {
        string value = config.Get("UserConfig", ConfigKey);
        return Enum.TryParse(value, out Style style) && Enum.IsDefined(typeof(Style), style) && style != Style.Off
            ? style
            : Style.Neutral;
    }

    public static bool Toggle(Game game)
    {
        bool enabled = !IsEnabled(game.config.data);
        game.config.data.Add("UserConfig", EnabledKey, enabled.ToString());
        game.config.Save();
        if (!enabled) game.audioControl.Narration.Stop();
        return enabled;
    }

    public static string PrepareText(string text, string gameType)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;

        text = Markup.Replace(LineBreak.Replace(text, "\n"), string.Empty);
        text = System.Net.WebUtility.HtmlDecode(text).Replace("\\n", "\n");
        if (gameType == "MoM")
        {
            foreach (string stat in MoMStats)
            {
                string key = "{" + stat.ToLowerInvariant() + "}";
                text = text.Replace(key, " " + stat + " ");
                string symbol = EventManager.CHARS_MAP["MoM"][key];
                text = text.Replace(symbol, " " + stat + " ");
            }
        }
        text = PrivateUseIcons.Replace(text, " ");
        return (gameType == "D2E" ? DescentIcons.Replace(text, " ") : text).Trim();
    }

    public static bool HasSpawnCue(string eventName, string text)
    {
        return eventName.StartsWith("EventSpawn", StringComparison.OrdinalIgnoreCase)
            || SpawnCue.IsMatch(text ?? string.Empty);
    }

    public static string GetLanguage(StringKey key, string currentLanguage)
    {
        DictionaryI18n dictionary = LocalizationRead.selectDictionary(key.dict);
        if (dictionary == null) return currentLanguage;

        dictionary.GetValue(key.key, out string language);
        return language ?? currentLanguage;
    }

    public void Play(Game game, string text, StringKey key)
    {
        Stop();
        Enqueue(game, text, key);
    }

    public void Enqueue(Game game, string text, StringKey key, GameObject owner = null)
    {
        if (!IsSupported || !IsEnabled(game.config.data)
            || game.audioControl.IsRecordedNarrationPlaying(key.fullKey)) return;

        text = PrepareText(text, game.gameType.TypeName());
        if (string.IsNullOrWhiteSpace(text)) return;

        Style style = GetStyle(game.config.data);
        pending.Enqueue(new SpeechRequest
        {
            text = text,
            key = key.fullKey,
            language = GetLanguage(key, game.currentLang),
            rate = style == Style.Suspense ? 0.90f : style == Style.Dramatic ? 1.04f : 1f,
            pitch = style == Style.Suspense ? 0.96f : 1f,
            style = style,
            cutscene = game.CurrentQuest == null || game.CurrentQuest.IsNarrationCutscene(),
            owner = owner
        });
    }

    private void StartSpeech(SpeechRequest request, AudioSource source)
    {
        current = request;
        if ((SupportsWindowsSpeech || IsLinux) && IsEnglish(request.language))
            neural = NeuralNarration.TryStart(source, request.text, request.style, request.cutscene);
        if (neural != null) return;
        if (IsAndroid) StartAndroidSpeech(request);
        else if (IsMac || SupportsWindowsSpeech) StartDesktopSpeech(request);
        else current = null;
    }

    public static bool IsRecordedTrack(string questPath, string track, string[] addedComponents = null)
    {
        string extension = Path.GetExtension(track).ToLowerInvariant();
        if (extension != ".ogg" && extension != ".wav" && extension != ".mp3") return false;

        string name = Path.GetFileNameWithoutExtension(track);
        return name.EndsWith(".text", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".uitext", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".narration", StringComparison.OrdinalIgnoreCase)
            || IsRecordedIntroTrack(questPath, track, addedComponents)
            || IsPossessedRecording(questPath, track, addedComponents);
    }

    public static bool IsRecordedIntroTrack(string questPath, string track, string[] addedComponents = null)
    {
        // A Strain on Reality plays its recorded prologue as three legacy music tracks.
        string overlay;
        switch (Path.GetFileName(track).ToLowerInvariant())
        {
            case "part1.ogg": overlay = "UIIntro_Text1"; break;
            case "part2.ogg": overlay = "UIIntro_Text2"; break;
            case "part3.ogg": overlay = "UIIntro_Text_SecondInvest"; break;
            default: return false;
        }

        string scenarioDirectory = Path.GetDirectoryName(questPath);
        bool hasKnownOverlay = addedComponents != null && Array.IndexOf(addedComponents, overlay) >= 0;
        if (!hasKnownOverlay && !string.Equals(Path.GetFileNameWithoutExtension(scenarioDirectory),
            "StrainOnReality", StringComparison.OrdinalIgnoreCase)) return false;

        string folder = Path.GetDirectoryName(track);
        string language = Path.GetFileName(folder);
        return string.Equals(folder, scenarioDirectory, StringComparison.OrdinalIgnoreCase)
            || string.Equals(language, "English", StringComparison.OrdinalIgnoreCase)
            || string.Equals(language, "Polish", StringComparison.OrdinalIgnoreCase)
            || string.Equals(language, "Spanish", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPossessedRecording(string questPath, string track, string[] addedComponents)
    {
        // Possessed 1.2 assigns localized narration to the music channel of these overlays.
        string overlay;
        switch (Path.GetFileName(track).ToLowerInvariant())
        {
            case "opening.ogg": overlay = "UIIntroductionText"; break;
            case "goodending.ogg": overlay = "UIEpilogueWinText"; break;
            case "investigatordied.ogg": overlay = "UIEpilogueDeadInvNoOlkothText"; break;
            case "investigatordied2.ogg": overlay = "UIEpilogueDeadInvOlkothText"; break;
            default: return false;
        }

        string scenarioDirectory = Path.GetDirectoryName(questPath);
        bool hasKnownOverlay = addedComponents != null && Array.IndexOf(addedComponents, overlay) >= 0;
        if (!hasKnownOverlay && !string.Equals(Path.GetFileNameWithoutExtension(scenarioDirectory),
            "Possessed", StringComparison.OrdinalIgnoreCase)) return false;

        string folder = Path.GetDirectoryName(track);
        string language = Path.GetFileName(folder);
        return string.Equals(folder, scenarioDirectory, StringComparison.OrdinalIgnoreCase)
            || string.Equals(language, "English", StringComparison.OrdinalIgnoreCase)
            || string.Equals(language, "Italian", StringComparison.OrdinalIgnoreCase)
            || string.Equals(language, "Spanish", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsEnglish(string language)
    {
        return string.Equals(language, "English", StringComparison.OrdinalIgnoreCase)
            || string.Equals(language, "en", StringComparison.OrdinalIgnoreCase)
            || (language != null && language.StartsWith("en-", StringComparison.OrdinalIgnoreCase));
    }

    private void StartAndroidSpeech(SpeechRequest request)
    {
        try
        {
            if (androidSpeech == null)
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    androidSpeech = new AndroidJavaObject("com.bruce.valkyrie.OfflineNarration", activity);
            }

            androidSpeech.Call("speak", request.text, GetLanguageTag(request.language), request.rate, request.pitch);
        }
        catch (AndroidJavaException ex)
        {
            current = null;
            ValkyrieDebug.Log("Warning: Unable to start Android narration: " + ex.Message);
        }
    }

    private static string GetLanguageTag(string language)
    {
        if (string.IsNullOrWhiteSpace(language)) return "en";
        foreach (CultureInfo culture in CultureInfo.GetCultures(CultureTypes.NeutralCultures))
        {
            if (string.Equals(culture.EnglishName, language, StringComparison.OrdinalIgnoreCase))
                return culture.Name;
        }
        return language.Replace('_', '-');
    }

    private void StartDesktopSpeech(SpeechRequest request)
    {
        try
        {
            if (IsMac)
            {
                int rate = (int)Math.Round(180 * request.rate);
                StartProcess("/usr/bin/say", "-r " + rate, request.text);
            }
            else
            {
                string shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                StartProcess(shell, SpeechArguments, JsonUtility.ToJson(request));
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException || ex is IOException)
        {
            StopSpeech();
            ValkyrieDebug.Log("Warning: Unable to start scenario narration: " + ex.Message);
        }
    }

    private void StartProcess(string executable, string arguments, string input)
    {
        speechProcess = Process.Start(new ProcessStartInfo(executable, arguments)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardInput = true
        });
        Stream pipe = speechProcess.StandardInput.BaseStream;
        byte[] data = Encoding.UTF8.GetBytes(input);
        // Long scenario text can fill the pipe while the process starts.
        inputTask = Task.Run(() =>
        {
            using (pipe) pipe.Write(data, 0, data.Length);
        });
    }

    public void Update(AudioSource source, Audio audio)
    {
        if (current != null && (!current.IsVisible || audio.IsRecordedNarrationPlaying(current.key)
            || audio.IsRecordedNarrationLoading(current.key))) StopSpeech();

        if (neural != null)
        {
            if (neural.Update()) return;

            bool started = neural.StartedPlayback;
            neural.Dispose();
            neural = null;
            if (!started)
            {
                ValkyrieDebug.Log("Warning: Neural narration failed.");
                if (SupportsWindowsSpeech)
                {
                    StartDesktopSpeech(current);
                    return;
                }
            }
            current = null;
        }

        if (androidSpeech != null && current != null)
        {
            if (androidSpeech.Call<bool>("isActive")) return;
            current = null;
        }

        if (speechProcess != null)
        {
            if (!speechProcess.HasExited) return;

            if (speechProcess.ExitCode != 0)
                ValkyrieDebug.Log("Warning: System voice could not play scenario narration (exit code " + speechProcess.ExitCode + ").");
            StopSpeech();
        }

        while (pending.Count > 0)
        {
            SpeechRequest request = pending.Peek();
            if (!request.IsVisible || audio.IsRecordedNarrationPlaying(request.key))
            {
                pending.Dequeue();
                continue;
            }

            if (audio.IsRecordedNarrationLoading(request.key)) return;

            pending.Dequeue();
            StartSpeech(request, source);
            return;
        }
    }

    public void Stop()
    {
        pending.Clear();
        StopSpeech();
    }

    public void Shutdown()
    {
        Stop();
        if (androidSpeech == null) return;
        androidSpeech.Call("close");
        androidSpeech.Dispose();
        androidSpeech = null;
    }

    private void StopSpeech()
    {
        current = null;
        androidSpeech?.Call("stop");
        neural?.Dispose();
        neural = null;
        CloseProcess();
    }

    private void CloseProcess()
    {
        if (speechProcess == null) return;

        try
        {
            if (!speechProcess.HasExited)
            {
                speechProcess.Kill();
                speechProcess.WaitForExit(100);
            }
        }
        catch (InvalidOperationException)
        {
            // The process exited between the check and Kill.
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            ValkyrieDebug.Log("Warning: Unable to stop scenario narration: " + ex.Message);
        }
        finally
        {
            // Observe a failed stdin write, including a broken pipe after cancellation.
            inputTask?.ContinueWith(task => { var error = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
            inputTask = null;
            speechProcess.Dispose();
            speechProcess = null;
        }
    }

    [Serializable]
    private sealed class SpeechRequest
    {
        public string text;
        public string language;
        public float rate;
        public float pitch;
        [NonSerialized] public string key;
        [NonSerialized] public Style style;
        [NonSerialized] public bool cutscene;
        [NonSerialized] public GameObject owner;

        public bool IsVisible => ReferenceEquals(owner, null) || owner != null;
    }

    // The script is fixed. Scenario text travels through stdin as UTF-8 data and is spoken as plain text.
    private static readonly string SpeechArguments = "-NoLogo -NoProfile -NonInteractive -EncodedCommand "
        + Convert.ToBase64String(Encoding.Unicode.GetBytes(SpeechScript));

    private const string SpeechScript = @"
$ErrorActionPreference = 'Stop'
$encoding = New-Object System.Text.UTF8Encoding($false)
$reader = New-Object System.IO.StreamReader([Console]::OpenStandardInput(), $encoding)
$request = ConvertFrom-Json -InputObject ($reader.ReadToEnd())
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$engine = [Windows.Media.SpeechSynthesis.SpeechSynthesizer,Windows.Media.SpeechSynthesis,ContentType=WindowsRuntime]
$audioType = [Windows.Media.SpeechSynthesis.SpeechSynthesisStream,Windows.Media.SpeechSynthesis,ContentType=WindowsRuntime]
$asTask = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.IsGenericMethod -and $_.GetParameters().Length -eq 1 -and
        $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
} | Select-Object -First 1
$synth = New-Object $engine.FullName
try {
    $voice = $engine::AllVoices | Where-Object {
        $culture = [Globalization.CultureInfo]::GetCultureInfo($_.Language)
        $_.Language -eq $request.language -or
            $culture.EnglishName.Split('(')[0].Trim() -eq $request.language
    } | Select-Object -First 1
    if ($voice) { $synth.Voice = $voice }
    $synth.Options.SpeakingRate = $request.rate
    $synth.Options.AudioPitch = $request.pitch
    $operation = $synth.SynthesizeTextToStreamAsync($request.text)
    $task = $asTask.MakeGenericMethod($audioType).Invoke($null, @($operation))
    $speech = $task.GetAwaiter().GetResult()
    try {
        $wave = [System.IO.WindowsRuntimeStreamExtensions]::AsStreamForRead($speech.GetInputStreamAt(0))
        try {
            $buffer = New-Object System.IO.MemoryStream
            try {
                $wave.CopyTo($buffer)
                $buffer.Position = 0
                $player = New-Object System.Media.SoundPlayer($buffer)
                try { $player.PlaySync() } finally { $player.Dispose() }
            } finally { $buffer.Dispose() }
        } finally { $wave.Dispose() }
    } finally { $speech.Dispose() }
} finally { $synth.Dispose() }
";
}
