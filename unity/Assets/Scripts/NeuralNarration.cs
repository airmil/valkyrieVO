using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using ValkyrieTools;

public sealed class NeuralNarration : IDisposable
{
    private enum Tone { Neutral, Suspense, Dramatic, Question }

    private static readonly Regex Dialogue = new Regex("“([^”]+)”|\"([^\"]+)\"");
    private static readonly Regex SentenceBreak = new Regex(@"(?<=[.!?…])\s+|\r?\n+");
    private static readonly Regex Quiet = new Regex(@"\b(whisper\w*|silence|silent|creak\w*|uneasy|dread|lurking|afraid)\b", RegexOptions.IgnoreCase);
    private static readonly Regex Urgent = new Regex(@"\b(shout\w*|scream\w*|yell\w*|run|hurry|quickly|suddenly)\b", RegexOptions.IgnoreCase);
    private static readonly Regex SpeakerName = new Regex(@"^\s*[,—-]?\s*(?:(?:said|asked|whispered|shouted|yelled)\s+([A-Z][a-z]+)|([A-Z][a-z]+)\s+(?:said|asked|whispered|shouted|yelled))\b");
    private static readonly Regex Delivery = new Regex(@"^\s*[,—-]?\s*(?:\p{L}+\s+)?(whisper\w*|shout\w*|yell\w*|scream\w*)\b", RegexOptions.IgnoreCase);
    private readonly AudioSource source;
    private readonly List<Segment> segments = new List<Segment>();
    private readonly string directory;
    private Process process;
    private static readonly string CacheDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Valkyrie", "Narration", "libritts-r-v1");
    private readonly List<Segment> workerSegments = new List<Segment>();
    private UnityWebRequest download;
    private UnityWebRequestAsyncOperation loading;
    private AudioClip clip;
    private int ready;
    private int next;
    private volatile bool outputClosed;
    private double resumeAt;

    public bool StartedPlayback { get; private set; }

    public static NeuralNarration TryStart(AudioSource source, string text, ScenarioNarration.Style style, bool cutscene)
    {
        if (source == null) return null;
        string voiceDirectory = Path.Combine(Application.streamingAssetsPath, "Narration");
        string piper = ScenarioNarration.IsLinux
            ? Path.Combine(voiceDirectory, "piper", "piper")
            : Path.Combine(voiceDirectory, "piper.exe");
        string model = Path.Combine(voiceDirectory, "en_US-libritts_r-medium.onnx");
        if (!File.Exists(piper) || !File.Exists(model)) return null;

        var narration = new NeuralNarration(source);
        try
        {
            narration.BuildSegments(text, style, cutscene);
            if (narration.segments.Count == 0) return null;
            narration.Start(piper, model);
            return narration;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException
            || ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception)
        {
            narration.Dispose();
            ValkyrieDebug.Log("Warning: Unable to start neural narration: " + ex.Message);
            return null;
        }
    }

    private NeuralNarration(AudioSource source)
    {
        this.source = source;
        directory = Path.Combine(Path.GetTempPath(), "valkyrie-narration-" + Guid.NewGuid().ToString("N"));
    }

    private void BuildSegments(string text, ScenarioNarration.Style style, bool cutscene)
    {
        int narrator = cutscene ? GetCutsceneNarrator(text) : 24;
        int position = 0;
        int dialogueIndex = 0;
        foreach (Match quote in Dialogue.Matches(text))
        {
            AddSentences(text.Substring(position, quote.Index - position), narrator, style, cutscene);
            string spoken = quote.Groups[1].Success ? quote.Groups[1].Value : quote.Groups[2].Value;
            position = quote.Index + quote.Length;
            string following = text.Substring(position, Math.Min(64, text.Length - position));
            Match attribution = SpeakerName.Match(following);
            int speaker = 1 + dialogueIndex++ % 2;
            if (attribution.Success)
            {
                string name = attribution.Groups[1].Success ? attribution.Groups[1].Value : attribution.Groups[2].Value;
                int hash = 0;
                foreach (char letter in name) hash = unchecked(hash * 31 + char.ToUpperInvariant(letter));
                speaker = 1 + (hash & 1);
            }

            Match delivery = Delivery.Match(following);
            Tone? tone = null;
            if (delivery.Success)
                tone = Quiet.IsMatch(delivery.Groups[1].Value) ? Tone.Suspense : Tone.Dramatic;

            AddSentences(spoken, speaker, style, cutscene, tone);
        }

        AddSentences(text.Substring(position), narrator, style, cutscene);
    }

    private static int GetCutsceneNarrator(string text)
    {
        int urgent = Urgent.Matches(text).Count;
        int quiet = Quiet.Matches(text).Count;
        if (urgent >= 2 && urgent >= quiet) return 22; // H
        if (quiet >= 2 && quiet > urgent) return 7; // F
        return 71; // K
    }

    private void AddSentences(string text, int speaker, ScenarioNarration.Style style,
        bool cutscene, Tone? delivery = null)
    {
        foreach (string part in SentenceBreak.Split(text))
        {
            string sentence = part.Trim().TrimStart(',', '—').TrimStart();
            if (sentence.Length == 0) continue;

            Tone tone = delivery ?? (sentence.EndsWith("?", StringComparison.Ordinal) ? Tone.Question
                : sentence.EndsWith("!", StringComparison.Ordinal) || Urgent.IsMatch(sentence) ? Tone.Dramatic
                : Quiet.IsMatch(sentence) || sentence.EndsWith("…", StringComparison.Ordinal)
                    || sentence.EndsWith("...", StringComparison.Ordinal) ? Tone.Suspense
                : style == ScenarioNarration.Style.Suspense ? Tone.Suspense
                : style == ScenarioNarration.Style.Dramatic ? Tone.Dramatic
                : Tone.Neutral);
            if (segments.Count == 0 && sentence.Length > 100)
            {
                int boundary = sentence.LastIndexOf(' ', 100);
                if (boundary > 45)
                {
                    AddSegment(sentence.Substring(0, boundary), speaker, tone, cutscene, true);
                    sentence = sentence.Substring(boundary + 1);
                }
            }

            AddSegment(sentence, speaker, tone, cutscene, false);
        }
    }

    private void AddSegment(string text, int speaker, Tone tone, bool cutscene, bool continuation)
    {
        var request = new PiperLine
        {
            text = text,
            speaker_id = speaker,
            output_file = Path.Combine(directory, segments.Count.ToString(CultureInfo.InvariantCulture) + ".wav")
        };
        segments.Add(new Segment
        {
            Request = request,
            Pitch = (tone == Tone.Suspense ? 0.91f : tone == Tone.Dramatic ? 1.07f : tone == Tone.Question ? 1.03f : 1f)
                * (cutscene ? 0.94f : 1f) * (speaker == 1 || speaker == 2 ? 0.92f : 1f),
            Volume = tone == Tone.Suspense ? 0.79f : tone == Tone.Dramatic ? 1f : 0.9f,
            Pause = continuation ? 0f : (tone == Tone.Suspense ? 0.32f : tone == Tone.Dramatic ? 0.08f : 0.16f)
                + (cutscene || speaker == 1 || speaker == 2 ? 0.1f : 0f)
        });
    }

    private static string CachePath(PiperLine request)
    {
        using (var sha = SHA256.Create())
        {
            string key = request.speaker_id.ToString(CultureInfo.InvariantCulture) + "\n" + request.text;
            string hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "");
            return Path.Combine(CacheDirectory, hash + ".wav");
        }
    }

    private static bool IsReadyWave(string file)
    {
        if (!File.Exists(file)) return false;

        try
        {
            using (var wave = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                return wave.Length > 44 && wave.ReadByte() == 'R' && wave.ReadByte() == 'I'
                    && wave.ReadByte() == 'F' && wave.ReadByte() == 'F';
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void SaveCache(Segment segment)
    {
        string temporary = segment.CachePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (IsReadyWave(segment.CachePath)) return;
            for (int attempt = 0; attempt < 4 && !IsReadyWave(segment.Request.output_file); attempt++)
                Thread.Sleep(10);

            if (!IsReadyWave(segment.Request.output_file)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(segment.CachePath));
            File.Copy(segment.Request.output_file, temporary);
            if (!IsReadyWave(segment.CachePath))
            {
                if (File.Exists(segment.CachePath)) File.Replace(temporary, segment.CachePath, null);
                else File.Move(temporary, segment.CachePath);
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            // The game can play from temporary output if the cache cannot be written.
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }
    }

    private void Start(string piper, string model)
    {
        string arguments = "--quiet --json-input --model \"" + model + "\" --output_file \""
            + Path.Combine(directory, "voice.wav") + "\" --sentence_silence 0.06";
        var input = new StringBuilder();
        foreach (Segment segment in segments)
        {
            segment.CachePath = CachePath(segment.Request);
            if (IsReadyWave(segment.CachePath))
            {
                segment.CachedFile = segment.CachePath;
                continue;
            }

            segment.WorkerIndex = workerSegments.Count;
            workerSegments.Add(segment);
            input.AppendLine(JsonUtility.ToJson(segment.Request));
        }

        if (workerSegments.Count == 0)
        {
            outputClosed = true;
            return;
        }

        Directory.CreateDirectory(directory);

        process = new Process
        {
            StartInfo = new ProcessStartInfo(piper, arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true
            }
        };
        process.OutputDataReceived += (_, args) =>
        {
            if (args.Data == null) outputClosed = true;
            else if (args.Data.Length > 0)
            {
                int index = Interlocked.Increment(ref ready) - 1;
                if (index < workerSegments.Count) SaveCache(workerSegments[index]);
            }
        };
        process.Start();
        process.BeginOutputReadLine();
        Stream pipe = process.StandardInput.BaseStream;
        byte[] bytes = Encoding.UTF8.GetBytes(input.ToString());
        Task.Run(() =>
        {
            try
            {
                using (pipe) pipe.Write(bytes, 0, bytes.Length);
            }
            catch (IOException)
            {
                // Cancellation or worker exit closes the input pipe.
            }
            catch (ObjectDisposedException)
            {
                // Cancellation may dispose the pipe before the writer starts.
            }
        });
    }

    public bool Update()
    {
        if (clip != null)
        {
            if (source.isPlaying) return true;

            UnityEngine.Object.Destroy(clip);
            clip = null;
            source.clip = null;
            resumeAt = AudioSettings.dspTime + segments[next - 1].Pause;
        }

        if (next >= segments.Count) return false;
        if (download == null)
        {
            Segment nextSegment = segments[next];
            if (nextSegment.CachedFile == null && nextSegment.WorkerIndex >= Volatile.Read(ref ready)) return !outputClosed;

            string file = nextSegment.CachedFile ?? nextSegment.Request.output_file;
            try
            {
                using (var wave = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (wave.Length <= 44) return !outputClosed;
                }
            }
            catch (IOException)
            {
                return !outputClosed;
            }

            string url = new Uri(file).AbsoluteUri;
            download = UnityWebRequestMultimedia.GetAudioClip(url, AudioType.WAV);
            loading = download.SendWebRequest();
        }

        if (!loading.isDone || AudioSettings.dspTime < resumeAt) return true;

        if (!download.isNetworkError && !download.isHttpError)
            clip = DownloadHandlerAudioClip.GetContent(download);
        download.Dispose();
        download = null;
        if (clip == null) return false;

        source.clip = clip;
        Segment segment = segments[next++];
        source.pitch = segment.Pitch;
        source.volume = segment.Volume;
        source.Play();
        StartedPlayback = true;
        return true;
    }

    public void Dispose()
    {
        if (source != null)
        {
            source.Stop();
            source.clip = null;
        }
        if (clip != null) UnityEngine.Object.Destroy(clip);
        download?.Dispose();

        if (process != null)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit(100);
                }
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception ex)
            {
                ValkyrieDebug.Log("Warning: Unable to stop the neural narrator: " + ex.Message);
            }
            finally
            {
                process.Dispose();
            }
        }

        try
        {
            foreach (Segment segment in segments)
                File.Delete(segment.Request.output_file);
            if (Directory.Exists(directory)) Directory.Delete(directory);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            ValkyrieDebug.Log("Warning: Unable to remove temporary neural narration: " + ex.Message);
        }
    }

    private sealed class Segment
    {
        public PiperLine Request;
        public string CachePath;
        public int WorkerIndex;
        public string CachedFile;
        public float Pitch;
        public float Volume;
        public float Pause;
    }

    [Serializable]
    private sealed class PiperLine
    {
        public string text;
        public int speaker_id;
        public string output_file;
    }
}
