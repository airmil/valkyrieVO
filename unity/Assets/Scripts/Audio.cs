using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ValkyrieTools;

public class Audio : MonoBehaviour
{
    public ScenarioNarration Narration { get; } = new ScenarioNarration();
    private AudioSource narrationSource;
    private AudioClip spawnCue;
    // An empty key covers all text for recordings that use the legacy naming convention.
    private Dictionary<AudioClip, string> recordedMusic = new Dictionary<AudioClip, string>();
    private string currentMusicNarration;
    private readonly List<string> loadingRecordedMusic = new List<string>();
    private readonly List<string> loadingRecordedEffects = new List<string>();
    private readonly Dictionary<string, double> recordedEffects = new Dictionary<string, double>();

    public bool IsRecordedNarrationLoading(string key) =>
        (musicVolume > 0 && (loadingRecordedMusic.Contains(key) || loadingRecordedMusic.Contains(string.Empty) || IsNextMusicRecording(key)))
        || (effectVolume > 0 && (loadingRecordedEffects.Contains(key) || loadingRecordedEffects.Contains(string.Empty)));

    public bool IsRecordedNarrationPlaying(string key) =>
        (musicVolume > 0 && audioSource != null && audioSource.isPlaying
            && (currentMusicNarration == key || currentMusicNarration == string.Empty))
        || (effectVolume > 0 && (EffectIsPlaying(key) || EffectIsPlaying(string.Empty)));

    private bool IsNextMusicRecording(string key) =>
        music != null && musicIndex < music.Count && recordedMusic.TryGetValue(music[musicIndex], out var next)
        && (next == key || next == string.Empty);

    private bool EffectIsPlaying(string key) =>
        recordedEffects.TryGetValue(key, out double end) && AudioSettings.dspTime < end;

    public AudioSource audioSource;
    public AudioSource audioSourceEffect;
    public GameObject effectsObject;
    public AudioClip eventClip;
    public List<AudioClip> music;
    public bool fadeOut = false;
    public bool fetchingMusic = false;
    public int musicIndex = 0;
    public float effectVolume;
    public float musicVolume;
    public List<AudioClip> defaultQuestMusic;

    void Start()
    {
        Game game = Game.Get();
        audioSource = gameObject.AddComponent<AudioSource>();
        narrationSource = gameObject.AddComponent<AudioSource>();
        narrationSource.playOnAwake = false;
        string vSet = game.config.data.Get("UserConfig", "music");
        float.TryParse(vSet, out musicVolume);
        if (vSet.Length == 0) musicVolume = 1;
        audioSource.volume = musicVolume;

        gameObject.transform.SetParent(game.cc.gameObject.transform);
        music = new List<AudioClip>();
        defaultQuestMusic = null;

        effectsObject = new GameObject("audioeffects");
        effectsObject.transform.SetParent(game.cc.gameObject.transform);
        audioSourceEffect = effectsObject.AddComponent<AudioSource>();
        vSet = game.config.data.Get("UserConfig", "effects");
        float.TryParse(vSet, out effectVolume);
        if (vSet.Length == 0) effectVolume = 1;
    }

    private void Update()
    {
        Narration.Update(narrationSource, this);
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused && !Application.runInBackground) Narration.Stop();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) Narration.Stop();
    }

    private void OnDisable()
    {
        Narration.Shutdown();
        if (spawnCue != null) Destroy(spawnCue);
    }

    public void PlaySpawnCue()
    {
        if (audioSourceEffect == null || effectVolume <= 0) return;
        if (spawnCue == null)
        {
            const int sampleRate = 22050;
            var samples = new float[sampleRate / 4];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / sampleRate;
                float envelope = Mathf.Min(1, t * 170) * Mathf.Exp(-17 * t);
                float low = Mathf.Sin(2 * Mathf.PI * (112 * t - 100 * t * t));
                float high = Mathf.Sin(2 * Mathf.PI * 231 * t);
                samples[i] = envelope * (0.32f * low + 0.09f * high);
            }
            spawnCue = AudioClip.Create("Spawn cue", samples.Length, 1, sampleRate, false);
            spawnCue.SetData(samples, 0);
        }

        audioSourceEffect.PlayOneShot(spawnCue, effectVolume);
    }

    private void FixedUpdate()
    {
        if (fadeOut)
        {
            audioSource.volume -= 0.01f;
            if (audioSource.volume <= 0)
            {
                audioSource.volume = 0;
                fadeOut = false;
                audioSource.Stop();
            }
        }
        if (!audioSource.isPlaying)
        {
            audioSource.volume = musicVolume;
            UpdateMusic();
        }
    }

    public void StopMusic()
    {
        PlayMusic(new List<string>());
    }
    
    public void PlayDefaultQuestMusic(List<string> fileNames)
    {
        StartCoroutine(LoadMusic(fileNames, true, new Dictionary<string, string>()));
    }

    public void PlayMusic(List<string> fileNames, string[] addedComponents = null,
        Dictionary<string, string> recorded = null)
    {
        if (recorded == null) recorded = new Dictionary<string, string>();
        foreach (string file in fileNames)
        {
            if (!recorded.ContainsKey(file) && IsRecordedNarration(file, addedComponents))
                recorded[file] = string.Empty;
        }

        loadingRecordedMusic.AddRange(recorded.Values);
        StartCoroutine(LoadMusic(fileNames, false, recorded));
    }

    private static bool IsRecordedNarration(string file, string[] addedComponents = null)
    {
        string questPath = Game.Get()?.CurrentQuest?.qd?.questPath;
        return ScenarioNarration.IsSupported && !string.IsNullOrEmpty(questPath) && File.Exists(file)
            && ScenarioNarration.IsRecordedTrack(questPath, file, addedComponents);
    }

    public void PlayTrait(string trait)
    {
        List<string> files = new List<string>();
        foreach (AudioData ad in Game.Get().cd.Values<AudioData>())
        {
            if (ad.ContainsTrait(trait))
            {
                files.Add(ad.file);
            }
        }
        if (files.Count > 0) StartCoroutine(PlayEffect(files[Random.Range(0, files.Count)]));
    }

    public void Play(string file, string narrationKey = null)
    {
        if (file.Length == 0) return;

        if (narrationKey == null && IsRecordedNarration(file)) narrationKey = string.Empty;
        if (narrationKey != null) loadingRecordedEffects.Add(narrationKey);
        StartCoroutine(PlayEffect(file, narrationKey));
    }

    public void PlayTest()
    {
        AudioClip test = (AudioClip)Resources.Load("test");
        audioSourceEffect.PlayOneShot(test, effectVolume);
    }

    private IEnumerator LoadMusic(List<string> fileNames, bool isDefaultQuestMusic, Dictionary<string, string> narratedTracks)
    {
        while (fetchingMusic)
        {
            yield return null;
        }
        fetchingMusic = true;
        List<AudioClip> newMusic = new List<AudioClip>();
        var newRecordedMusic = new Dictionary<AudioClip, string>();
        foreach (string s in fileNames)
        {
            string fileName = s;
            using (UnityEngine.Networking.UnityWebRequest uwr = UnityEngine.Networking.UnityWebRequestMultimedia.GetAudioClip(new System.Uri(fileName).AbsoluteUri, AudioType.UNKNOWN))
            {
                yield return uwr.SendWebRequest();
                if (!uwr.isNetworkError && !uwr.isHttpError)
                {
                    var clip = UnityEngine.Networking.DownloadHandlerAudioClip.GetContent(uwr);
                    if (clip == null) continue;
                    newMusic.Add(clip);
                    if (narratedTracks.TryGetValue(fileName, out string narrationKey))
                        newRecordedMusic.Add(clip, narrationKey);
                }
            }
        }
        music = newMusic;
        recordedMusic = newRecordedMusic;
        foreach (string key in narratedTracks.Values) loadingRecordedMusic.Remove(key);
        if (isDefaultQuestMusic)
        {
            defaultQuestMusic = music;
        }

        musicIndex = 0;
        fetchingMusic = false;
        if (audioSource.isPlaying) fadeOut = true;
    }

    public IEnumerator PlayEffect(string fileName, string narrationKey = null)
    {
        using (UnityEngine.Networking.UnityWebRequest uwr = UnityEngine.Networking.UnityWebRequestMultimedia.GetAudioClip(new System.Uri(fileName).AbsoluteUri, AudioType.UNKNOWN))
        {
            yield return uwr.SendWebRequest();
            if (uwr.isNetworkError || uwr.isHttpError)
            {
                ValkyrieDebug.Log("Warning: Unable to load audio: " + fileName + " Error: " + uwr.error);
            }
            else
            {
                var clip = UnityEngine.Networking.DownloadHandlerAudioClip.GetContent(uwr);
                if (clip != null)
                {
                    if (narrationKey != null && effectVolume > 0)
                    {
                        recordedEffects.TryGetValue(narrationKey, out double previousEnd);
                        recordedEffects[narrationKey] = System.Math.Max(previousEnd, AudioSettings.dspTime + clip.length);
                    }
                    audioSourceEffect.PlayOneShot(clip, effectVolume);
                }
            }
        }
        if (narrationKey != null) loadingRecordedEffects.Remove(narrationKey);
    }

    public void UpdateMusic()
    {
        if (music.Count == 0)
            return;

        // if previous music has ended, play or restart default quest music
        if (musicIndex >= music.Count)
        {
            musicIndex = 0;
            if (defaultQuestMusic != null && defaultQuestMusic.Count > 0)
            { 
                music = defaultQuestMusic;
            }
        }

        audioSource.clip = music[musicIndex];
        recordedMusic.TryGetValue(audioSource.clip, out currentMusicNarration);
        audioSource.Play();
        // Set next music

        musicIndex++;
    }

    public void StopAudioEffect()
    {
        recordedEffects.Clear();
        if(audioSourceEffect!=null)
            audioSourceEffect.Stop();
    }
}
