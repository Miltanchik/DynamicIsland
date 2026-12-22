using System;
using System.Collections.Generic;
using System.Reflection;
using System.Web.Script.Serialization;

namespace DynamicIslandTests
{
    internal static class Program
    {
        private static int _passed = 0;
        private static int _failed = 0;
        private static readonly List<string> _failures = new List<string>();

        private static void AssertTrue(bool cond, string name, string detail = "")
        {
            if (cond)
            {
                _passed++;
                Console.WriteLine("  [PASS] " + name);
            }
            else
            {
                _failed++;
                string msg = name + (string.IsNullOrEmpty(detail) ? "" : " (" + detail + ")");
                _failures.Add(msg);
                Console.WriteLine("  [FAIL] " + msg);
            }
        }

        private static void AssertFalse(bool cond, string name, string detail = "")
        {
            AssertTrue(!cond, name, detail);
        }

        private static void AssertEq<T>(T expected, T actual, string name)
        {
            bool eq = EqualityComparer<T>.Default.Equals(expected, actual);
            AssertTrue(eq, name, eq ? "" : string.Format("expected={0}, actual={1}", expected, actual));
        }

        private static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                Console.Error.WriteLine("Usage: DynamicIslandTests.exe <path-to-DynamicIslandWin.exe>");
                return 2;
            }

            string exePath = args[0];
            Assembly asm = Assembly.LoadFrom(exePath);

            Console.WriteLine("=== Dynamic Island Spec Test Suite ===");

            // -----------------------------------------------------------------
            // 1. Config tests (existing + new ignore_browser_video)
            // -----------------------------------------------------------------
            Type cfgType = asm.GetType("DynamicIslandWin.IslandConfigData");
            AssertTrue(cfgType != null, "IslandConfigData type exists");
            if (cfgType != null)
            {
                object cfg = Activator.CreateInstance(cfgType);
                PropertyInfo pOpacity = cfgType.GetProperty("game_metrics_opacity_pct");
                PropertyInfo pCustomPos = cfgType.GetProperty("game_metrics_custom_pos");
                PropertyInfo pIgnoreVid = cfgType.GetProperty("ignore_browser_video");
                PropertyInfo pIgnoreVidMig = cfgType.GetProperty("ignore_video_v375_applied");

                AssertTrue(pOpacity != null, "Config has game_metrics_opacity_pct");
                AssertTrue(pCustomPos != null, "Config has game_metrics_custom_pos");
                AssertTrue(pIgnoreVid != null, "Config has ignore_browser_video property");
                AssertTrue(pIgnoreVidMig != null, "Config has ignore_video_v375_applied migration flag");

                if (pIgnoreVid != null)
                {
                    AssertEq(true, (bool)pIgnoreVid.GetValue(cfg, null), "ignore_browser_video defaults to true in v3.7.5");
                    pIgnoreVid.SetValue(cfg, false, null);
                    var ser = new JavaScriptSerializer();
                    string json = ser.Serialize(cfg);
                    object cfg2 = ser.Deserialize(json, cfgType);
                    AssertEq(false, (bool)pIgnoreVid.GetValue(cfg2, null), "ignore_browser_video survives JSON roundtrip (false)");
                }
            }

            // -----------------------------------------------------------------
            // 2. CoreAudioBridge WASAPI audible browser check method exists
            // -----------------------------------------------------------------
            Type audioType = asm.GetType("DynamicIslandWin.CoreAudioBridge");
            AssertTrue(audioType != null, "CoreAudioBridge type exists");
            if (audioType != null)
            {
                MethodInfo mAudible = audioType.GetMethod("HasAudibleBrowserAudio", BindingFlags.Public | BindingFlags.Instance);
                AssertTrue(mAudible != null, "CoreAudioBridge.HasAudibleBrowserAudio(string) exists");
            }

            // -----------------------------------------------------------------
            // 3. BrowserMediaFilter specification tests (hover-preview + ignore_browser_video)
            // -----------------------------------------------------------------
            Type filterType = asm.GetType("DynamicIslandWin.BrowserMediaFilter");
            AssertTrue(filterType != null, "BrowserMediaFilter type exists");
            if (filterType != null)
            {
                MethodInfo mReset = filterType.GetMethod("ResetAll", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mIsBrowserVideo = filterType.GetMethod("IsBrowserVideoSession", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mIsBrowserMusic = filterType.GetMethod("IsBrowserMusicService", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mEval = filterType.GetMethod("EvaluateBrowserSession", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mCompactMedia = filterType.GetMethod("ShouldDisplayCompactMedia", BindingFlags.Public | BindingFlags.Static);

                AssertTrue(mReset != null && mIsBrowserVideo != null && mIsBrowserMusic != null && mEval != null && mCompactMedia != null,
                    "BrowserMediaFilter exposes required static API methods");

                if (mReset != null && mIsBrowserVideo != null && mIsBrowserMusic != null && mEval != null && mCompactMedia != null)
                {
                    // --- 3A. Classification: Browser Video vs Browser Music ---
                    // IsBrowserVideoSession(bool isBrowser, bool smtcTypeVideo, bool smtcTypeMusic, string title, string artist, string browserWindowTitle)
                    AssertTrue((bool)mIsBrowserVideo.Invoke(null, new object[] { true, true, false, "Funny Cats", "Channel", "Funny Cats - YouTube - Opera" }),
                        "YouTube SMTC Video in Opera is classified as browser video");
                    AssertTrue((bool)mIsBrowserVideo.Invoke(null, new object[] { true, false, false, "CS2 Highlights", "Streamer", "Streamer - Twitch - Opera" }),
                        "Twitch tab with Unknown SMTC type is classified as browser video via window title");
                    AssertTrue((bool)mIsBrowserVideo.Invoke(null, new object[] { true, false, false, "Обзор авто", "Rutube", "" }),
                        "Rutube session is classified as browser video");
                    AssertTrue((bool)mIsBrowserVideo.Invoke(null, new object[] { true, false, false, "Влог", "VK Видео", "" }),
                        "VK Video session is classified as browser video");

                    // Browser music services MUST NOT be classified as browser video
                    AssertFalse((bool)mIsBrowserVideo.Invoke(null, new object[] { true, false, true, "Дым", "71degrees", "YouTube Music - Opera" }),
                        "YouTube Music is NOT classified as browser video");
                    AssertFalse((bool)mIsBrowserVideo.Invoke(null, new object[] { true, false, false, "Track", "Artist", "VK Музыка - Opera" }),
                        "VK Music in browser is NOT classified as browser video");
                    AssertFalse((bool)mIsBrowserVideo.Invoke(null, new object[] { true, false, false, "Chill Mix", "SoundCloud", "SoundCloud - Chrome" }),
                        "SoundCloud in browser is NOT classified as browser video");
                    AssertFalse((bool)mIsBrowserVideo.Invoke(null, new object[] { true, false, true, "Track", "Artist", "Apple Music - Edge" }),
                        "Apple Music in browser is NOT classified as browser video");
                    AssertFalse((bool)mIsBrowserVideo.Invoke(null, new object[] { false, false, true, "Track", "Yandex Music", "" }),
                        "Dedicated desktop music app is never browser video");

                    // --- 3B. Hover-preview anti-stickiness state machine ---
                    // EvaluateBrowserSession(string appId, string trackKey, int playbackStatus, bool hasAudibleAudio, bool wasapiAvailable, bool isBrowserVideo, bool ignoreBrowserVideo, int nowTick, out bool isConfirmedAudibleForVideoHide)
                    // SMTC PlaybackStatus: 0=Closed, 1=Opened, 2=Changing, 3=Stopped, 4=Playing, 5=Paused

                    // Scenario 1: Silent YouTube hover-preview (Playing, NO WASAPI audio) -> MUST be rejected even after 5 seconds!
                    mReset.Invoke(null, null);
                    object[] p1a = new object[] { "Opera.exe", "Hover Video::Channel", 4, false, true, true, false, 1000, false };
                    bool r1a = (bool)mEval.Invoke(null, p1a);
                    AssertFalse(r1a, "Silent hover-preview at t=0ms is rejected");
                    AssertFalse((bool)p1a[8], "Silent hover-preview does NOT trigger video auto-hide");

                    object[] p1b = new object[] { "Opera.exe", "Hover Video::Channel", 4, false, true, true, false, 6500, false };
                    bool r1b = (bool)mEval.Invoke(null, p1b);
                    AssertFalse(r1b, "Silent hover-preview held for 5.5s without WASAPI sound is STILL rejected");
                    AssertFalse((bool)p1b[8], "Silent hover-preview after 5.5s STILL does not trigger video auto-hide");

                    // Moving cursor away transitions preview to Paused (5) or Stopped (3) -> MUST NOT stick!
                    object[] p1c = new object[] { "Opera.exe", "Hover Video::Channel", 5, false, true, true, false, 6800, false };
                    AssertFalse((bool)mEval.Invoke(null, p1c), "Unconfirmed hover-preview transitioning to Paused is rejected (never sticks)");

                    object[] p1d = new object[] { "Opera.exe", "Hover Video::Channel", 3, false, true, true, false, 7000, false };
                    AssertFalse((bool)mEval.Invoke(null, p1d), "Stopped browser session is always rejected");

                    // Scenario 2: Brief audible blip (<1200ms) then stopped -> NOT captured
                    mReset.Invoke(null, null);
                    object[] p2a = new object[] { "Opera.exe", "Quick Clip::Ch", 4, true, true, true, false, 10000, false };
                    AssertFalse((bool)mEval.Invoke(null, p2a), "Audible browser video at t=0ms waits for confirmation threshold");
                    object[] p2b = new object[] { "Opera.exe", "Quick Clip::Ch", 4, true, true, true, false, 10600, false };
                    AssertFalse((bool)mEval.Invoke(null, p2b), "Audible browser video at t=600ms (<1200ms) is not yet captured");
                    object[] p2c = new object[] { "Opera.exe", "Quick Clip::Ch", 5, false, true, true, false, 10700, false };
                    AssertFalse((bool)mEval.Invoke(null, p2c), "Unconfirmed short clip paused at 700ms does NOT stick");

                    // Scenario 3: Real YouTube video with sound (>=1200ms), ignore_browser_video=false -> ACCEPTED, stays on Pause, clears on Stopped/Closed
                    mReset.Invoke(null, null);
                    object[] p3a = new object[] { "Opera.exe", "Real Video::Creator", 4, true, true, true, false, 20000, false };
                    mEval.Invoke(null, p3a);
                    object[] p3b = new object[] { "Opera.exe", "Real Video::Creator", 4, true, true, true, false, 21300, false };
                    bool r3b = (bool)mEval.Invoke(null, p3b);
                    AssertTrue(r3b, "Real audible browser video playing >=1.2s is accepted when ignore_browser_video=false");
                    AssertTrue((bool)p3b[8], "Confirmed audible browser video flags video auto-hide");

                    // User pauses the real video -> stays controllable on island
                    object[] p3c = new object[] { "Opera.exe", "Real Video::Creator", 5, false, true, true, false, 23000, false };
                    AssertTrue((bool)mEval.Invoke(null, p3c), "Confirmed real browser video stays available when Paused");

                    // User closes/stops video -> IMMEDIATELY cleared!
                    object[] p3d = new object[] { "Opera.exe", "Real Video::Creator", 3, false, true, true, false, 24000, false };
                    AssertFalse((bool)mEval.Invoke(null, p3d), "Confirmed browser video immediately clears on Stopped");
                    object[] p3e = new object[] { "Opera.exe", "Real Video::Creator", 5, false, true, true, false, 24500, false };
                    AssertFalse((bool)mEval.Invoke(null, p3e), "After Stopped, stale Paused state does NOT resurrect session");

                    // Scenario 4: ignore_browser_video=true -> blocks even confirmed audible YouTube video, while STILL reporting video-hide flag AND allowing browser music!
                    mReset.Invoke(null, null);
                    object[] p4a = new object[] { "Opera.exe", "Real Video::Creator", 4, true, true, true, true, 30000, false };
                    mEval.Invoke(null, p4a);
                    object[] p4b = new object[] { "Opera.exe", "Real Video::Creator", 4, true, true, true, true, 31500, false };
                    bool r4b = (bool)mEval.Invoke(null, p4b);
                    AssertFalse(r4b, "ignore_browser_video=true rejects audible browser video from Island UI");
                    AssertTrue((bool)p4b[8], "ignore_browser_video=true STILL keeps video auto-hide detection working");

                    // Browser music (YouTube Music / VK Music) MUST pass when ignore_browser_video=true!
                    object[] p4c = new object[] { "Chrome.exe", "Song::Artist", 4, true, true, false, true, 30000, false };
                    mEval.Invoke(null, p4c);
                    object[] p4d = new object[] { "Chrome.exe", "Song::Artist", 4, true, true, false, true, 31500, false };
                    AssertTrue((bool)mEval.Invoke(null, p4d), "ignore_browser_video=true STILL allows audible browser music (YouTube Music / VK Music)");

                    // Scenario 5: Instant toggle OFF -> ON hides already-confirmed browser video immediately
                    mReset.Invoke(null, null);
                    object[] p5a = new object[] { "Opera.exe", "Movie::Studio", 4, true, true, true, false, 40000, false };
                    mEval.Invoke(null, p5a);
                    object[] p5b = new object[] { "Opera.exe", "Movie::Studio", 4, true, true, true, false, 41500, false };
                    AssertTrue((bool)mEval.Invoke(null, p5b), "Confirmed video visible while toggle is OFF");
                    object[] p5c = new object[] { "Opera.exe", "Movie::Studio", 4, true, true, true, true, 41600, false };
                    AssertFalse((bool)mEval.Invoke(null, p5c), "Toggling ignore_browser_video ON immediately drops the active browser video");

                    // Scenario 6: New hover-preview trackKey replaces paused real video -> unconfirmed new track is rejected
                    mReset.Invoke(null, null);
                    object[] p6a = new object[] { "Opera.exe", "Real Video::A", 4, true, true, true, false, 50000, false };
                    mEval.Invoke(null, p6a);
                    object[] p6b = new object[] { "Opera.exe", "Real Video::A", 4, true, true, true, false, 51500, false };
                    AssertTrue((bool)mEval.Invoke(null, p6b), "First real video confirmed");
                    object[] p6c = new object[] { "Opera.exe", "Hover Preview::B", 4, false, true, true, false, 53000, false };
                    AssertFalse((bool)mEval.Invoke(null, p6c), "Switching to silent hover preview on another card immediately rejects it");

                    // Scenario 7: Compact HUD ghost-card prevention
                    AssertFalse((bool)mCompactMedia.Invoke(null, new object[] { false, "Hover Video", true }),
                        "ShouldDisplayCompactMedia returns false when NativeSession is null (no ghost card)");
                    AssertFalse((bool)mCompactMedia.Invoke(null, new object[] { true, "Не воспроизводится", false }),
                        "ShouldDisplayCompactMedia returns false for default empty placeholder without cover");
                    AssertTrue((bool)mCompactMedia.Invoke(null, new object[] { true, "Дым", true }),
                        "ShouldDisplayCompactMedia returns true for real active session");
                }

                // -----------------------------------------------------------------
                // 4. Local Video Filtering (v3.7.5: browser AND local files/players)
                // -----------------------------------------------------------------
                MethodInfo mIsLocalVideo = filterType.GetMethod("IsLocalVideoSession", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mIsLocalVideo != null, "BrowserMediaFilter.IsLocalVideoSession exists");
                if (mIsLocalVideo != null)
                {
                    // IsLocalVideoSession(string appId, bool smtcTypeVideo, bool smtcTypeMusic, string title)
                    AssertTrue((bool)mIsLocalVideo.Invoke(null, new object[] { "Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", true, false, "vacation.mp4" }),
                        "Win11 Media Player (ZuneMusic) with SMTC Video + .mp4 is local video");
                    AssertTrue((bool)mIsLocalVideo.Invoke(null, new object[] { "Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", false, false, "promo_tiktok.mp4" }),
                        "Win11 Media Player (ZuneMusic) with Unknown type + .mp4 extension is local video");
                    AssertTrue((bool)mIsLocalVideo.Invoke(null, new object[] { "Microsoft.ZuneVideo_8wekyb3d8bbwe!Microsoft.ZuneVideo", false, false, "Clip" }),
                        "Movies & TV (ZuneVideo) is local video");
                    AssertTrue((bool)mIsLocalVideo.Invoke(null, new object[] { "Microsoft.Windows.Photos_8wekyb3d8bbwe!App", false, false, "IMG_1234" }),
                        "Windows Photos playing media is local video");
                    AssertTrue((bool)mIsLocalVideo.Invoke(null, new object[] { "vlc.exe", false, false, "Movie_1080p" }),
                        "VLC with Unknown SMTC type is local video");
                    AssertTrue((bool)mIsLocalVideo.Invoke(null, new object[] { "PotPlayerMini64.exe", false, false, "Episode 01.mkv" }),
                        "PotPlayer playing .mkv is local video");
                    AssertTrue((bool)mIsLocalVideo.Invoke(null, new object[] { "mpc-hc64.exe", true, false, "Trailer.mov" }),
                        "MPC-HC playing .mov is local video");
                    AssertTrue((bool)mIsLocalVideo.Invoke(null, new object[] { "wmplayer.exe", false, false, "Clip.avi" }),
                        "Legacy Windows Media Player playing .avi is local video");
                    AssertTrue((bool)mIsLocalVideo.Invoke(null, new object[] { "UnknownPlayer.exe", true, false, "Any Video" }),
                        "Any app with MediaPlaybackType.Video is classified as video");

                    // Pure music apps & audio in Win11 Media Player MUST NOT be filtered as local video
                    AssertFalse((bool)mIsLocalVideo.Invoke(null, new object[] { "Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", false, true, "Track.flac" }),
                        "Win11 Media Player playing Music (.flac) is NOT local video");
                    AssertFalse((bool)mIsLocalVideo.Invoke(null, new object[] { "Spotify.exe", false, true, "Blinding Lights" }),
                        "Spotify music track is NOT local video");
                    AssertFalse((bool)mIsLocalVideo.Invoke(null, new object[] { "ru.yandex.desktop.music", false, true, "Дым" }),
                        "Yandex Music track is NOT local video");
                    AssertFalse((bool)mIsLocalVideo.Invoke(null, new object[] { "AIMP.exe", false, false, "Song.mp3" }),
                        "AIMP playing .mp3 is NOT local video");
                }
            }

            // -----------------------------------------------------------------
            // 5. Hex-AUMID resolution, zero raw-hex UI leak, session lifecycle & DismissSession (v3.7.5)
            // -----------------------------------------------------------------
            Type ctrlType = asm.GetType("DynamicIslandWin.MultiPlayerMediaController");
            AssertTrue(ctrlType != null, "MultiPlayerMediaController type exists");
            if (ctrlType != null)
            {
                MethodInfo mIsHex = ctrlType.GetMethod("IsHexAumid", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mResolveHex = ctrlType.GetMethod("ResolveHexAumid", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mFriendly = ctrlType.GetMethod("FormatFriendlyAppName", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mIsBrowser = ctrlType.GetMethod("IsBrowserAppId", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mIsDedMusic = ctrlType.GetMethod("IsDedicatedMusicApp", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mShouldDrop = ctrlType.GetMethod("ShouldDropSessionStatus", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mDismiss = ctrlType.GetMethod("DismissSession", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mShouldSuppress = ctrlType.GetMethod("ShouldSuppressDismissedSession", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mResetDismiss = ctrlType.GetMethod("ResetDismissedSessions", BindingFlags.Public | BindingFlags.Static);

                AssertTrue(mIsHex != null && mResolveHex != null, "Hex-AUMID helper methods exist");
                if (mIsHex != null && mResolveHex != null && mFriendly != null && mIsBrowser != null && mIsDedMusic != null)
                {
                    AssertTrue((bool)mIsHex.Invoke(null, new object[] { "308046B0AF4A39CB" }), "16-char hex AUMID detected");
                    AssertTrue((bool)mIsHex.Invoke(null, new object[] { "deadbeef01234567" }), "Lowercase 16-char hex AUMID detected");
                    AssertFalse((bool)mIsHex.Invoke(null, new object[] { "Spotify.exe" }), "Spotify.exe is not hex AUMID");
                    AssertFalse((bool)mIsHex.Invoke(null, new object[] { "Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic" }), "UWP AUMID is not hex AUMID");

                    string resolvedFf = (string)mResolveHex.Invoke(null, new object[] { "308046B0AF4A39CB", "" });
                    AssertTrue(!string.IsNullOrEmpty(resolvedFf) && resolvedFf.IndexOf("Firefox", StringComparison.OrdinalIgnoreCase) >= 0,
                        "Known Firefox hex-AUMID 308046B0AF4A39CB resolves to Firefox", "got=" + resolvedFf);
                    AssertTrue((bool)mIsBrowser.Invoke(null, new object[] { "308046B0AF4A39CB" }),
                        "Known Firefox hex-AUMID is recognized as browser");
                    AssertEq("Firefox", (string)mFriendly.Invoke(null, new object[] { "308046B0AF4A39CB" }),
                        "FormatFriendlyAppName maps 308046B0AF4A39CB to Firefox");

                    // Unresolved arbitrary hex-AUMID MUST NEVER leak raw hex to UI and MUST NOT get dedicated music priority
                    string unknownHex = "A1B2C3D4E5F60718";
                    string friendlyUnknown = (string)mFriendly.Invoke(null, new object[] { unknownHex });
                    AssertFalse(string.Equals(friendlyUnknown, unknownHex, StringComparison.OrdinalIgnoreCase),
                        "FormatFriendlyAppName NEVER returns raw unresolved hex-AUMID", "got=" + friendlyUnknown);
                    AssertFalse((bool)mIsHex.Invoke(null, new object[] { friendlyUnknown }),
                        "FormatFriendlyAppName output for unknown hex is human-friendly, not hex", "got=" + friendlyUnknown);
                    AssertFalse((bool)mIsDedMusic.Invoke(null, new object[] { unknownHex }),
                        "Unresolved hex-AUMID is NOT treated as dedicated music player");
                }

                AssertTrue(mShouldDrop != null, "MultiPlayerMediaController.ShouldDropSessionStatus exists");
                if (mShouldDrop != null)
                {
                    // ShouldDropSessionStatus(bool isBrowser, int pbStatus, bool hasRealMeta)
                    AssertTrue((bool)mShouldDrop.Invoke(null, new object[] { false, 0, true }), "Local Closed (0) session is dropped");
                    AssertTrue((bool)mShouldDrop.Invoke(null, new object[] { false, 3, true }), "Local Stopped (3) session is dropped");
                    AssertTrue((bool)mShouldDrop.Invoke(null, new object[] { false, 1, false }), "Local Opened (1) without metadata is dropped");
                    AssertTrue((bool)mShouldDrop.Invoke(null, new object[] { false, 2, false }), "Local Changing (2) without metadata is dropped");
                    AssertTrue((bool)mShouldDrop.Invoke(null, new object[] { true, 3, true }), "Browser Stopped (3) session is dropped");
                    AssertFalse((bool)mShouldDrop.Invoke(null, new object[] { false, 4, true }), "Local Playing (4) session is kept");
                    AssertFalse((bool)mShouldDrop.Invoke(null, new object[] { false, 5, true }), "Local Paused (5) session with live process is kept");
                }

                AssertTrue(mDismiss != null && mShouldSuppress != null && mResetDismiss != null,
                    "DismissSession / ShouldSuppressDismissedSession / ResetDismissedSessions exist");
                if (mDismiss != null && mShouldSuppress != null && mResetDismiss != null)
                {
                    mResetDismiss.Invoke(null, null);
                    // Dismiss a paused stale file -> stays suppressed while same track remains paused
                    mDismiss.Invoke(null, new object[] { "Microsoft.ZuneMusic", "clip.mp4::", false });
                    AssertTrue((bool)mShouldSuppress.Invoke(null, new object[] { "Microsoft.ZuneMusic", "clip.mp4::", false }),
                        "Dismissed paused session remains suppressed on next poll");
                    // User starts playing the same track again -> suppression clears!
                    AssertFalse((bool)mShouldSuppress.Invoke(null, new object[] { "Microsoft.ZuneMusic", "clip.mp4::", true }),
                        "Dismissed paused session re-appears when playback starts (Paused -> Playing)");

                    // Dismiss an actively playing session -> stays suppressed while still playing the same track
                    mResetDismiss.Invoke(null, null);
                    mDismiss.Invoke(null, new object[] { "Spotify.exe", "Song A::Artist", true });
                    AssertTrue((bool)mShouldSuppress.Invoke(null, new object[] { "Spotify.exe", "Song A::Artist", true }),
                        "Dismissed playing session stays suppressed for same track while playing");
                    // Track changes -> suppression clears!
                    AssertFalse((bool)mShouldSuppress.Invoke(null, new object[] { "Spotify.exe", "Song B::Artist", true }),
                        "Dismissed session re-appears when track changes");

                    // ClearDismissedSession (triggered on Stopped/Closed/dead process) unblocks re-opening same track
                    MethodInfo mClearDismiss = ctrlType.GetMethod("ClearDismissedSession", BindingFlags.Public | BindingFlags.Static);
                    AssertTrue(mClearDismiss != null, "MultiPlayerMediaController.ClearDismissedSession exists");
                    if (mClearDismiss != null)
                    {
                        mResetDismiss.Invoke(null, null);
                        mDismiss.Invoke(null, new object[] { "Spotify.exe", "Song A::Artist", true });
                        mClearDismiss.Invoke(null, new object[] { "Spotify.exe" });
                        AssertFalse((bool)mShouldSuppress.Invoke(null, new object[] { "Spotify.exe", "Song A::Artist", true }),
                            "ClearDismissedSession unblocks reopened session after Stopped/Closed");
                    }
                }
            }

            // -----------------------------------------------------------------
            // 6. Overlay Form exposes HasActiveMediaSession & ClearCurrentMediaSession
            // -----------------------------------------------------------------
            Type formType = asm.GetType("DynamicIslandWin.DynamicIslandOverlayForm");
            AssertTrue(formType != null, "DynamicIslandOverlayForm type exists");
            if (formType != null)
            {
                AssertTrue(formType.GetMethod("HasActiveMediaSession", BindingFlags.Public | BindingFlags.Instance) != null,
                    "DynamicIslandOverlayForm.HasActiveMediaSession() exists");
                AssertTrue(formType.GetMethod("ClearCurrentMediaSession", BindingFlags.Public | BindingFlags.Instance) != null,
                    "DynamicIslandOverlayForm.ClearCurrentMediaSession() exists");
            }

            Console.WriteLine(string.Format("=== Result: {0} passed, {1} failed ===", _passed, _failed));
            if (_failed > 0)
            {
                Console.Error.WriteLine("Failures:");
                foreach (var f in _failures) Console.Error.WriteLine("  - " + f);
                return 1;
            }
            return 0;
        }
    }
}
