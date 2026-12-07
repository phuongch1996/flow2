using UnityEngine;

public sealed partial class PantryGameplay
{
    private const string SoundKey = "Pantry.Sound";
    private const string MusicKey = "Pantry.Music";
    private const float MusicVolume = .46f;

    private enum SoundCue { Tap, Launch, Shot, Hit, Break, Booster, Win, Lose }

    private static readonly string[] SoundFiles =
        { "tap", "launch", "shot", "hit", "break", "booster", "win", "lose" };
    private static readonly float[] SoundVolumes = { .46f, .5f, .32f, .36f, .44f, .52f, .7f, .62f };
    private static readonly float[] SoundCooldowns = { .06f, .10f, .085f, .09f, .08f, .15f, 0f, 0f };

    private AudioSource musicSource;
    private AudioSource soundSource;
    private AudioClip homeMusic;
    private AudioClip gameMusic;
    private AudioClip[] soundClips;
    private float[] nextSoundAt;
    private float musicDuckUntil;
    private bool soundEnabled;
    private bool musicEnabled;
    private bool playedWinSound;
    private bool playedLossSound;

    private void InitializeAudio()
    {
        soundEnabled = PlayerPrefs.GetInt(SoundKey, 1) != 0;
        musicEnabled = PlayerPrefs.GetInt(MusicKey, 1) != 0;
        if (FindAnyObjectByType<AudioListener>() == null)
            gameObject.AddComponent<AudioListener>();

        soundSource = AddAudioSource(loop: false);
        musicSource = AddAudioSource(loop: true);
        homeMusic = Resources.Load<AudioClip>("PantryAudio/home");
        gameMusic = Resources.Load<AudioClip>("PantryAudio/game");
        soundClips = new AudioClip[SoundFiles.Length];
        nextSoundAt = new float[SoundFiles.Length];
        for (var index = 0; index < SoundFiles.Length; index++)
            soundClips[index] = Resources.Load<AudioClip>("PantryAudio/" + SoundFiles[index]);
    }

    private AudioSource AddAudioSource(bool loop)
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = 0f;
        return source;
    }

    private void UpdateAudio()
    {
        if (musicSource == null)
            return;

        var now = Time.unscaledTime;
        var resultsVisible = !atHome && !settingsOpen && !tutorialOpen && !heartShopOpen &&
            purchaseBooster == Booster.None;
        if (resultsVisible && !playedWinSound && CanShowVictory(now))
        {
            playedWinSound = true;
            PlaySound(SoundCue.Win);
        }
        if (resultsVisible && lost && !reviewingLoss && !playedLossSound)
        {
            playedLossSound = true;
            PlaySound(SoundCue.Lose);
        }

        if (!musicEnabled)
            return;
        var track = atHome ? homeMusic : gameMusic;
        if (musicSource.clip != track)
        {
            musicSource.Stop();
            musicSource.clip = track;
            musicSource.volume = 0f;
        }
        if (track != null && !musicSource.isPlaying)
            musicSource.Play();
        var volume = now < musicDuckUntil ? MusicVolume * .28f : MusicVolume;
        musicSource.volume = Mathf.MoveTowards(musicSource.volume, volume, Time.unscaledDeltaTime * 1.9f);
    }

    private void PlaySound(SoundCue cue)
    {
        if (!soundEnabled || soundSource == null)
            return;
        var index = (int)cue;
        var clip = soundClips[index];
        var now = Time.unscaledTime;
        if (clip == null || now < nextSoundAt[index])
            return;
        nextSoundAt[index] = now + SoundCooldowns[index];
        soundSource.PlayOneShot(clip, SoundVolumes[index]);
        if (cue == SoundCue.Win || cue == SoundCue.Lose)
            musicDuckUntil = now + clip.length;
    }

    private void ToggleSound()
    {
        soundEnabled = !soundEnabled;
        PlayerPrefs.SetInt(SoundKey, soundEnabled ? 1 : 0);
        PlayerPrefs.Save();
        if (soundEnabled)
            PlaySound(SoundCue.Tap);
        else
        {
            soundSource.Stop();
            musicDuckUntil = 0f;
        }
    }

    private void ToggleMusic()
    {
        musicEnabled = !musicEnabled;
        PlayerPrefs.SetInt(MusicKey, musicEnabled ? 1 : 0);
        PlayerPrefs.Save();
        if (!musicEnabled)
            musicSource.Stop();
        else
            musicSource.volume = 0f;
    }
}
