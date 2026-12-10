package com.bruce.valkyrie;

import android.content.Context;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.speech.tts.TextToSpeech;
import android.speech.tts.UtteranceProgressListener;
import android.speech.tts.Voice;

import java.util.Locale;
import java.util.Set;

public final class OfflineNarration {
    private final TextToSpeech engine;
    private boolean ready;
    private boolean failed;
    private boolean active;
    private int generation;
    private String lastUtterance;
    private Runnable pending;

    public OfflineNarration(Context context) {
        Handler main = new Handler(Looper.getMainLooper());
        synchronized (this) {
            engine = new TextToSpeech(context.getApplicationContext(), new TextToSpeech.OnInitListener() {
                @Override public void onInit(final int status) {
                    main.post(new Runnable() {
                        @Override public void run() { initialized(status); }
                    });
                }
            });
        }
    }

    private synchronized void initialized(int status) {
        if (failed) return;
        ready = status == TextToSpeech.SUCCESS
                && engine.setOnUtteranceProgressListener(new UtteranceProgressListener() {
                    @Override public void onStart(String id) { }
                    @Override public void onDone(String id) { completed(id, false); }
                    @Override public void onError(String id) { completed(id, true); }
                    @Override public void onStop(String id, boolean interrupted) { completed(id, true); }
                }) == TextToSpeech.SUCCESS;
        failed = !ready;
        Runnable request = pending;
        pending = null;
        if (ready && request != null) request.run();
        else active = false;
    }

    public synchronized void speak(final String text, final String language, final float rate, final float pitch) {
        stop();
        if (failed || Build.VERSION.SDK_INT < 21) return;
        active = true;
        if (ready) speakNow(text, language, rate, pitch);
        else pending = new Runnable() {
            @Override public void run() { speakNow(text, language, rate, pitch); }
        };
    }

    private void speakNow(String text, String language, float rate, float pitch) {
        if (!selectVoice(language) || engine.setSpeechRate(rate) != TextToSpeech.SUCCESS
                || engine.setPitch(pitch) != TextToSpeech.SUCCESS) {
            active = false;
            return;
        }

        int max = TextToSpeech.getMaxSpeechInputLength();
        for (int start = 0; start < text.length();) {
            int end = start + Math.min(max, text.length() - start);
            if (end < text.length()) {
                int space = text.lastIndexOf(' ', end - 1);
                if (space > start) end = space + 1;
                else if (Character.isHighSurrogate(text.charAt(end - 1))) end--;
            }

            String id = generation + ":" + end;
            if (end == text.length()) lastUtterance = id;
            if (engine.speak(text.substring(start, end), TextToSpeech.QUEUE_ADD, null, id)
                    != TextToSpeech.SUCCESS) {
                stop();
                return;
            }
            start = end;
        }
    }

    private boolean selectVoice(String language) {
        Locale requested = Locale.forLanguageTag(language);
        Set<Voice> voices = engine.getVoices();
        if (voices == null) return false;

        Voice best = null;
        for (Voice voice : voices) {
            if (voice.isNetworkConnectionRequired()
                    || !voice.getLocale().getLanguage().equals(requested.getLanguage())
                    || (voice.getFeatures() != null
                        && voice.getFeatures().contains(TextToSpeech.Engine.KEY_FEATURE_NOT_INSTALLED))) continue;

            if (best == null || voice.getLocale().equals(requested)) best = voice;
            if (voice.getLocale().equals(requested)) break;
        }
        return best != null && engine.setVoice(best) == TextToSpeech.SUCCESS;
    }

    private synchronized void completed(String id, boolean error) {
        if (!active || id == null || !id.startsWith(generation + ":")) return;
        if (error) stop();
        else if (id.equals(lastUtterance)) active = false;
    }

    public synchronized boolean isActive() {
        return active;
    }

    public synchronized void stop() {
        pending = null;
        active = false;
        lastUtterance = null;
        generation++;
        if (ready) engine.stop();
    }

    public synchronized void close() {
        stop();
        failed = true;
        engine.shutdown();
    }
}
