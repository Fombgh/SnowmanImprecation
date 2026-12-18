// Snowman Imprection - multiplayer
// Proximity voice chat, sent headset-to-headset over the same links as everything else.
// Uses Opus (Concentus, pure C#, works on Quest/Android, Windows and Linux/SteamOS).
//
// Every setting is a public property so the in-game computer can change it, and is saved
// between sessions:  MicOn, MicVolume, VoiceVolume, NoiseGate, MicDevice, per-player mute/volume.

using System;
using System.Collections.Generic;
using Concentus;
using Concentus.Enums;
using UnityEngine;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

namespace SnowmanImprection.Net
{
    public class VoiceChat : MonoBehaviour
    {
        public static VoiceChat Instance { get; private set; }

        [Header("Defaults (players can change these on the computer)")]
        [SerializeField] bool micOnByDefault = true;
        [SerializeField, Range(0f, 3f)] float defaultMicVolume = 1f;
        [SerializeField, Range(0f, 2f)] float defaultVoiceVolume = 1f;
        [Tooltip("Mic level below which nothing is sent (stops breathing/fan noise). 0 = always send.")]
        [SerializeField, Range(0f, 0.1f)] float defaultNoiseGate = 0.01f;
        [SerializeField] int bitrate = 24000;

        // ---------------- settings API ----------------
        public bool MicOn { get => micOn; set { if (micOn == value) return; micOn = value; Save(); RestartMic(); SnowmanNetwork.Instance?.BroadcastMicState(); Changed(); } }
        public float MicVolume { get => micVolume; set { micVolume = Mathf.Clamp(value, 0f, 3f); Save(); Changed(); } }
        public float VoiceVolume { get => voiceVolume; set { voiceVolume = Mathf.Clamp(value, 0f, 2f); Save(); ApplyVolumes(); Changed(); } }
        public float NoiseGate { get => noiseGate; set { noiseGate = Mathf.Clamp(value, 0f, 0.1f); Save(); Changed(); } }
        public string MicDevice { get => micDevice; set { micDevice = value ?? ""; Save(); RestartMic(); Changed(); } }
        public static string[] AvailableMics => Microphone.devices;
        /// Current mic level 0..1, for a level meter on the computer screen.
        public float MicLevel { get; private set; }
        /// True while we are actually sending voice (mic on and above the noise gate).
        public bool IsTalking { get; private set; }
        public bool HasMicPermission { get; private set; }
        public event Action OnSettingsChanged;

        public void SetPlayerMuted(uint peer, bool muted) { Remote(peer).Muted = muted; ApplyVolumes(); Changed(); }
        public bool IsPlayerMuted(uint peer) => remotes.TryGetValue(peer, out var r) && r.Muted;
        public void SetPlayerVolume(uint peer, float v) { Remote(peer).Volume = Mathf.Clamp(v, 0f, 2f); ApplyVolumes(); Changed(); }
        public float GetPlayerVolume(uint peer) => remotes.TryGetValue(peer, out var r) ? r.Volume : 1f;
        public bool IsPlayerTalking(uint peer) => remotes.TryGetValue(peer, out var r) && Time.unscaledTime - r.LastPacket < 0.25f;

        bool micOn; float micVolume, voiceVolume, noiseGate; string micDevice = "";

        // ---------------- capture ----------------
        AudioClip micClip; string activeDevice; int micRate, frameSize, readPos;
        float[] frame; byte[] packet = new byte[1275];
        IOpusEncoder encoder; ushort seq; float gateHoldUntil;

        // ---------------- playback ----------------
        const int PlayRate = 48000, PlayFrame = 960; // 20 ms at 48 kHz
        class RemoteVoice
        {
            public AudioSource Source; public IOpusDecoder Decoder;
            public readonly float[] Ring = new float[PlayRate]; // 1 s
            public int Write, Read, Count; public bool Started;
            public ushort LastSeq; public bool HasSeq; public float LastPacket;
            public bool Muted; public float Volume = 1f;
            public readonly float[] Decode = new float[PlayFrame * 6];
            // voice pitch (set on the main thread, used on the audio thread)
            public volatile float Pitch = 1f;
            public readonly float[] Delay = new float[PitchWindow * 2];
            public int DelayWrite; public float Phase;
            /// How loud they are right now (0..~1, smoothed; written by the audio thread).
            public volatile float Level;
        }
        const int PitchWindow = 1920; // 40 ms grains for the pitch shifter

        /// Optional: the pitch each remote player's voice is played at (1 = their own voice). Be the Monster makes
        /// monsters deep and, to a monster, everyone else squeaky. Asked every frame on the main thread.
        public static Func<uint, float> PitchFor;

        /// How loud a remote player is speaking right now (0 = silent, ~1 = loud).
        public float GetPlayerLevel(uint peer) =>
            remotes.TryGetValue(peer, out var r) && Time.unscaledTime - r.LastPacket < 0.25f ? r.Level : 0f;
        readonly Dictionary<uint, RemoteVoice> remotes = new();
        static readonly Dictionary<uint, AudioSource> pendingSources = new();

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            micOn = PlayerPrefs.GetInt("snow.micOn", micOnByDefault ? 1 : 0) == 1;
            micVolume = PlayerPrefs.GetFloat("snow.micVol", defaultMicVolume);
            voiceVolume = PlayerPrefs.GetFloat("snow.voiceVol", defaultVoiceVolume);
            noiseGate = PlayerPrefs.GetFloat("snow.gate", defaultNoiseGate);
            micDevice = PlayerPrefs.GetString("snow.micDev", "");
            foreach (var kv in pendingSources) AttachRemoteSource(kv.Key, kv.Value);
            pendingSources.Clear();
        }

        void Start()
        {
            var net = SnowmanNetwork.Instance;
            if (net != null)
            {
                net.RegisterHandler(NetMsg.Voice, ReceiveVoice);
                net.OnPeerLeft += p => { if (remotes.TryGetValue(p.Id, out var r) && r.Source) r.Source.Stop(); remotes.Remove(p.Id); };
                net.OnJoinedRoom += _ => RestartMic();
                net.OnLeftRoom += StopMic;
            }
            RequestPermission();
        }

        void OnDestroy() { if (Instance == this) { StopMic(); Instance = null; } }

        void Save()
        {
            PlayerPrefs.SetInt("snow.micOn", micOn ? 1 : 0);
            PlayerPrefs.SetFloat("snow.micVol", micVolume);
            PlayerPrefs.SetFloat("snow.voiceVol", voiceVolume);
            PlayerPrefs.SetFloat("snow.gate", noiseGate);
            PlayerPrefs.SetString("snow.micDev", micDevice);
        }

        void Changed() => OnSettingsChanged?.Invoke();

        void RequestPermission()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (Permission.HasUserAuthorizedPermission(Permission.Microphone)) { HasMicPermission = true; RestartMic(); return; }
            var cb = new PermissionCallbacks();
            cb.PermissionGranted += _ => { HasMicPermission = true; RestartMic(); Changed(); };
            cb.PermissionDenied += _ => { HasMicPermission = false; Changed(); };
            Permission.RequestUserPermission(Permission.Microphone, cb);
#else
            HasMicPermission = true; RestartMic();
#endif
        }

        void RestartMic()
        {
            StopMic();
            var net = SnowmanNetwork.Instance;
            if (!micOn || !HasMicPermission || Microphone.devices.Length == 0) return;
            if (net == null || net.Status != NetStatus.InRoom) return; // mic only runs while in a room

            activeDevice = Array.IndexOf(Microphone.devices, micDevice) >= 0 ? micDevice : null; // null = default mic
            Microphone.GetDeviceCaps(activeDevice, out int minF, out int maxF);
            bool any = minF == 0 && maxF == 0;
            micRate = any || (minF <= 16000 && maxF >= 16000) ? 16000 : 48000; // Opus supports both
            frameSize = micRate / 50;
            frame = new float[frameSize];
            micClip = Microphone.Start(activeDevice, true, 1, micRate);
            readPos = 0;
            encoder = OpusCodecFactory.CreateEncoder(micRate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
            encoder.Bitrate = bitrate;
            encoder.UseInbandFEC = true;
            encoder.PacketLossPercent = 10;
        }

        void StopMic()
        {
            if (micClip != null) Microphone.End(activeDevice);
            micClip = null; encoder = null; IsTalking = false; MicLevel = 0f;
        }

        void Update()
        {
            var pitchFor = PitchFor;
            foreach (var kv in remotes) kv.Value.Pitch = pitchFor != null ? Mathf.Clamp(pitchFor(kv.Key), 0.5f, 2f) : 1f;
            if (micClip == null || encoder == null) return;
            var net = SnowmanNetwork.Instance;
            int pos = Microphone.GetPosition(activeDevice);
            int len = micClip.samples;
            int available = (pos - readPos + len) % len;
            while (available >= frameSize)
            {
                micClip.GetData(frame, readPos); // wraps around the looping clip
                readPos = (readPos + frameSize) % len;
                available -= frameSize;

                float sum = 0f;
                for (int i = 0; i < frameSize; i++) { float s = Mathf.Clamp(frame[i] * micVolume, -1f, 1f); frame[i] = s; sum += s * s; }
                float rms = Mathf.Sqrt(sum / frameSize);
                MicLevel = Mathf.Max(rms * 4f, MicLevel * 0.9f);

                if (rms >= noiseGate) gateHoldUntil = Time.unscaledTime + 0.3f;
                IsTalking = Time.unscaledTime < gateHoldUntil;
                if (!IsTalking || net == null || net.Status != NetStatus.InRoom) continue;

                int bytes = encoder.Encode(frame.AsSpan(0, frameSize), frameSize, packet.AsSpan(), packet.Length);
                if (bytes <= 0) continue;
                var w = net.Begin(NetMsg.Voice);
                w.U16(seq++);
                w.Bytes(packet, 0, bytes);
                net.SendToAll(w, false);
            }
        }

        // ---------------- receive ----------------
        RemoteVoice Remote(uint id)
        {
            if (!remotes.TryGetValue(id, out var r)) { r = new RemoteVoice(); remotes[id] = r; }
            return r;
        }

        /// Called by NetPlayer when a remote avatar spawns.
        public static void AttachRemoteSource(uint id, AudioSource src)
        {
            if (Instance == null) { pendingSources[id] = src; return; }
            var r = Instance.Remote(id);
            r.Source = src;
            r.Decoder ??= OpusCodecFactory.CreateDecoder(PlayRate, 1);
            src.spatialBlend = 1f;   // 3D proximity voice
            src.loop = true;
            src.playOnAwake = false;
            src.rolloffMode = AudioRolloffMode.Linear;
            if (src.maxDistance > 100f) src.maxDistance = 25f;
            src.clip = AudioClip.Create("voice_" + id, PlayRate, 1, PlayRate, true, data => Instance?.Fill(r, data));
            src.Play();
            Instance.ApplyVolumes();
        }

        void ApplyVolumes()
        {
            foreach (var r in remotes.Values)
                if (r.Source) r.Source.volume = r.Muted ? 0f : voiceVolume * r.Volume;
        }

        void ReceiveVoice(uint from, NetReader rd)
        {
            var r = Remote(from);
            if (r.Muted || r.Source == null) return;
            r.Decoder ??= OpusCodecFactory.CreateDecoder(PlayRate, 1);
            ushort s = rd.U16();
            var data = new ReadOnlySpan<byte>(rd.Buffer, rd.Position, rd.Remaining);
            r.LastPacket = Time.unscaledTime;

            if (r.HasSeq)
            {
                int gap = (ushort)(s - r.LastSeq);
                if (gap == 0 || gap > 30000) return; // duplicate or late
                // conceal up to 3 lost frames (the first using in-band FEC from this packet)
                for (int lost = Math.Min(gap - 1, 3); lost > 0; lost--)
                {
                    int n = lost == 1 ? r.Decoder.Decode(data, r.Decode.AsSpan(), PlayFrame, true)
                                      : r.Decoder.Decode(ReadOnlySpan<byte>.Empty, r.Decode.AsSpan(), PlayFrame, false);
                    Push(r, n);
                }
            }
            r.LastSeq = s; r.HasSeq = true;
            Push(r, r.Decoder.Decode(data, r.Decode.AsSpan(), r.Decode.Length, false));
        }

        void Push(RemoteVoice r, int samples)
        {
            if (samples <= 0) return;
            lock (r)
            {
                for (int i = 0; i < samples; i++)
                {
                    if (r.Count == r.Ring.Length) { r.Read = (r.Read + 1) % r.Ring.Length; r.Count--; } // overflow: drop oldest
                    r.Ring[r.Write] = r.Decode[i]; r.Write = (r.Write + 1) % r.Ring.Length; r.Count++;
                }
                if (r.Count > PlayRate / 4) { int drop = r.Count - PlayRate / 10; r.Read = (r.Read + drop) % r.Ring.Length; r.Count -= drop; } // catch up if far behind
            }
        }

        // The game's master volume (GameSounds.MasterVolume, on the AudioListener) turns everything down;
        // voices get that loudness back here so only the game's own sounds got quieter. Loud peaks are
        // rounded off softly instead of clipping.
        static readonly float VoiceGain = 1f / SnowmanImprection.Audio.GameSounds.MasterVolume;
        static float Boost(float x)
        {
            float y = x * VoiceGain;
            float a = y < 0f ? -y : y;
            return a <= 0.6f ? y : Math.Sign(y) * (0.6f + 0.4f * (float)Math.Tanh((a - 0.6f) / 0.4f));
        }

        // audio thread
        void Fill(RemoteVoice r, float[] data)
        {
            float sum = 0f;
            lock (r)
            {
                if (!r.Started && r.Count >= PlayRate * 6 / 100) r.Started = true; // 60 ms jitter buffer
                for (int i = 0; i < data.Length; i++)
                {
                    if (r.Started && r.Count > 0) { data[i] = Boost(r.Ring[r.Read]); r.Read = (r.Read + 1) % r.Ring.Length; r.Count--; }
                    else { data[i] = 0f; r.Started = false; }
                    sum += data[i] * data[i];
                }
            }
            float rms = data.Length > 0 ? (float)Math.Sqrt(sum / data.Length) * GameSounds_Master : 0f;
            r.Level = Math.Max(rms * 4f, r.Level * 0.85f);
            Shift(r, data);
        }

        static readonly float GameSounds_Master = SnowmanImprection.Audio.GameSounds.MasterVolume;

        /// Pitch shifting with no change in speed: the voice goes through a short delay line read by two
        /// cross-fading taps whose delay slides (a rising delay reads slower = lower, a falling one faster = higher).
        static void Shift(RemoteVoice r, float[] data)
        {
            float pitch = r.Pitch;
            var d = r.Delay;
            int n = d.Length;
            if (pitch > 0.99f && pitch < 1.01f)
            {   // normal voice: just keep the delay line filled so a change later starts smoothly
                for (int i = 0; i < data.Length; i++) { d[r.DelayWrite] = data[i]; r.DelayWrite = (r.DelayWrite + 1) % n; }
                return;
            }
            float step = (1f - pitch) / PitchWindow;
            for (int i = 0; i < data.Length; i++)
            {
                d[r.DelayWrite] = data[i];
                float p = r.Phase;
                float p2 = p + 0.5f; if (p2 >= 1f) p2 -= 1f;
                float w1 = (float)Math.Sin(Math.PI * p); w1 *= w1;   // sin^2 + cos^2 = 1: no loudness wobble
                float w2 = (float)Math.Sin(Math.PI * p2); w2 *= w2;
                data[i] = Tap(d, r.DelayWrite, 2f + p * PitchWindow) * w1 + Tap(d, r.DelayWrite, 2f + p2 * PitchWindow) * w2;
                r.DelayWrite = (r.DelayWrite + 1) % n;
                p += step;
                if (p >= 1f) p -= 1f; else if (p < 0f) p += 1f;
                r.Phase = p;
            }
        }

        static float Tap(float[] d, int write, float delay)
        {
            float pos = write - delay;
            int n = d.Length;
            while (pos < 0f) pos += n;
            int a = (int)pos; float f = pos - a;
            int b = a + 1; if (b >= n) b -= n;
            return d[a] * (1f - f) + d[b] * f;
        }
    }
}
