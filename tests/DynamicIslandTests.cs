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

                    // --- 3C. Strict default-deny browser allowlist (v3.7.6) ---
                    // Background/unclassified browser tabs with Unknown or Music SMTC type MUST be blocked unless whitelisted web music!
                    AssertTrue((bool)mIsBrowserVideo.Invoke(null, new object[] { true, false, false, "Random Video Title", "Some Channel", "" }),
                        "Unclassified browser tab (Unknown, empty window title) is default-denied as non-music");
                    AssertTrue((bool)mIsBrowserVideo.Invoke(null, new object[] { true, false, true, "YouTube Video in BG Tab", "Blogger", "" }),
                        "Browser tab reporting SMTC Music without whitelisted music service hint is default-denied");
                    AssertTrue((bool)mIsBrowserVideo.Invoke(null, new object[] { true, true, false, "Почему я ушёл со Spotify", "Блогер", "Почему я ушёл со Spotify - YouTube - Opera" }),
                        "Video mentioning 'Spotify' in title with SMTC Video is STILL blocked as video");
                    AssertTrue((bool)mIsBrowserVideo.Invoke(null, new object[] { true, false, true, "Топ треков Spotify 2026", "YouTube", "" }),
                        "YouTube video mentioning 'Spotify' with SMTC Music is STILL blocked as video");
                    AssertFalse((bool)mIsBrowserVideo.Invoke(null, new object[] { true, false, true, "Track", "Artist", "Яндекс Музыка - Opera" }),
                        "Yandex Music Web in browser is allowed");
                    AssertFalse((bool)mIsBrowserVideo.Invoke(null, new object[] { true, false, true, "Track", "Artist", "Spotify – Web Player - Chrome" }),
                        "Spotify Web Player in browser is allowed");
                    AssertFalse((bool)mIsBrowserVideo.Invoke(null, new object[] { true, false, true, "Track", "Artist", "Deezer - Edge" }),
                        "Deezer Web in browser is allowed");

                    MethodInfo mClearLatch = filterType.GetMethod("ClearLatchedClasses", BindingFlags.Public | BindingFlags.Static);
                    AssertTrue(mClearLatch != null, "BrowserMediaFilter.ClearLatchedClasses() exists");
                }

                // -----------------------------------------------------------------
                // 4. Local Video Filtering (v3.7.5 + v3.7.6)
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
                    AssertTrue((bool)mIsLocalVideo.Invoke(null, new object[] { "vlc.exe", false, true, "trailer.mp4 - VLC media player" }),
                        "VLC with .mp4 before suffix is local video even if SMTC says Music");
                    AssertTrue((bool)mIsLocalVideo.Invoke(null, new object[] { "vlc.exe", false, true, "Dune Part Two" }),
                        "Dedicated video player (VLC) with non-audio title is local video even if SMTC says Music");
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
            // 5. Hex-AUMID resolution, zero raw-hex UI leak, session lifecycle, DismissSession & Cover Art safety (v3.7.5 + v3.7.6)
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
                MethodInfo mAcceptCover = ctrlType.GetMethod("ShouldAcceptAsyncCoverResult", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mCoverKey = ctrlType.GetMethod("BuildCoverCacheKeyForValues", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mInvalidateCover = ctrlType.GetMethod("InvalidateActiveCoverLoads", BindingFlags.Public | BindingFlags.Static);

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
                    AssertTrue((bool)mIsBrowser.Invoke(null, new object[] { "chromium.exe" }),
                        "Chromium is recognized as browser");
                    AssertEq("Firefox", (string)mFriendly.Invoke(null, new object[] { "308046B0AF4A39CB" }),
                        "FormatFriendlyAppName maps 308046B0AF4A39CB to Firefox");

                    // Unresolved arbitrary hex-AUMID MUST NEVER leak raw hex to UI, MUST NOT get dedicated music priority,
                    // and MUST be treated as browser-like so it cannot bypass ignore_browser_video!
                    string unknownHex = "A1B2C3D4E5F60718";
                    string friendlyUnknown = (string)mFriendly.Invoke(null, new object[] { unknownHex });
                    AssertFalse(string.Equals(friendlyUnknown, unknownHex, StringComparison.OrdinalIgnoreCase),
                        "FormatFriendlyAppName NEVER returns raw unresolved hex-AUMID", "got=" + friendlyUnknown);
                    AssertFalse((bool)mIsHex.Invoke(null, new object[] { friendlyUnknown }),
                        "FormatFriendlyAppName output for unknown hex is human-friendly, not hex", "got=" + friendlyUnknown);
                    AssertFalse((bool)mIsDedMusic.Invoke(null, new object[] { unknownHex }),
                        "Unresolved hex-AUMID is NOT treated as dedicated music player");
                    AssertTrue((bool)mIsBrowser.Invoke(null, new object[] { unknownHex }),
                        "Unresolved hex-AUMID is routed through browser allowlist filter (cannot bypass ignore_browser_video)");
                }

                // Cover Art race-condition & cache-key tests (v3.7.6)
                AssertTrue(mAcceptCover != null && mCoverKey != null && mInvalidateCover != null,
                    "Cover art safety APIs exist (ShouldAcceptAsyncCoverResult, BuildCoverCacheKeyForValues, InvalidateActiveCoverLoads)");
                if (mAcceptCover != null && mCoverKey != null)
                {
                    // ShouldAcceptAsyncCoverResult(int requestGen, int currentGen, string expectedKey, string liveKey, bool isStalePrevHash, bool isBrowserOrVideo, bool isFinalAttempt)
                    AssertFalse((bool)mAcceptCover.Invoke(null, new object[] { 10, 11, "opera::ch::vidA", "opera::ch::vidA", false, true, true }),
                        "Stale async cover requestGen != currentGen is rejected");
                    AssertFalse((bool)mAcceptCover.Invoke(null, new object[] { 10, 10, "opera::ch::vidA", "opera::ch::vidB", false, true, true }),
                        "Async cover whose live SMTC track shifted (vidA -> vidB) is rejected");
                    AssertFalse((bool)mAcceptCover.Invoke(null, new object[] { 10, 10, "opera::ch::vidB", "opera::ch::vidB", true, true, false }),
                        "Stale duplicate hash from previous track is NEVER accepted on intermediate retry");
                    AssertFalse((bool)mAcceptCover.Invoke(null, new object[] { 10, 10, "opera::ch::vidB", "opera::ch::vidB", true, true, true }),
                        "Stale duplicate hash from previous video in browser is rejected even on final attempt");
                    AssertTrue((bool)mAcceptCover.Invoke(null, new object[] { 10, 10, "spotify::m83::song2", "spotify::m83::song2", true, false, true }),
                        "Same-album duplicate cover in dedicated music app is accepted on final attempt");
                    AssertTrue((bool)mAcceptCover.Invoke(null, new object[] { 10, 10, "opera::ch::vidB", "opera::ch::vidB", false, true, false }),
                        "Fresh non-stale cover matching requestGen and liveKey is accepted");

                    // BuildCoverCacheKeyForValues(string appId, string artist, string title)
                    string k1 = (string)mCoverKey.Invoke(null, new object[] { "Opera.exe", "Channel A", "Video One" });
                    string k2 = (string)mCoverKey.Invoke(null, new object[] { "Opera.exe", "Channel B", "Video Two" });
                    AssertTrue(!string.IsNullOrEmpty(k1) && !string.IsNullOrEmpty(k2) && !string.Equals(k1, k2, StringComparison.Ordinal),
                        "Cover cache key uniquely distinguishes different videos in the same browser");
                    AssertEq("", (string)mCoverKey.Invoke(null, new object[] { "Opera.exe", "", "YouTube" }),
                        "Generic placeholder title 'YouTube' without artist is NOT cached to prevent cross-video pollution");
                    AssertEq("", (string)mCoverKey.Invoke(null, new object[] { "Opera.exe", "", "" }),
                        "Empty title and artist NEVER produces an AppId-only cover cache key");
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

            // -----------------------------------------------------------------
            // 7. v4.0.0 New Modules Specification Tests (6 modules + Config)
            // -----------------------------------------------------------------
            if (cfgType != null)
            {
                object cfg4 = Activator.CreateInstance(cfgType);
                string[] boolProps = new string[]
                {
                    "enable_clipboard_shelf", "enable_quick_notes", "enable_smart_downloads",
                    "enable_ambient_glow", "enable_sys_lang_caps_pills", "enable_sys_bluetooth_pills",
                    "sys_pills_hide_fullscreen"
                };
                foreach (string pn in boolProps)
                    AssertTrue(cfgType.GetProperty(pn) != null, "Config v4.0.0 has " + pn);

                PropertyInfo pAmbient = cfgType.GetProperty("enable_ambient_glow");
                if (pAmbient != null)
                    AssertEq(true, (bool)pAmbient.GetValue(cfg4, null), "enable_ambient_glow defaults to true");

                PropertyInfo pHideFs = cfgType.GetProperty("sys_pills_hide_fullscreen");
                if (pHideFs != null)
                    AssertEq(true, (bool)pHideFs.GetValue(cfg4, null), "sys_pills_hide_fullscreen defaults to true");

                AssertTrue(cfgType.GetProperty("game_profiles") != null, "Config v4.0.0 has game_profiles list");
                AssertTrue(cfgType.GetProperty("game_default_preset") != null, "Config v4.0.0 has game_default_preset");
            }

            // 7A. ClipboardShelfManager (max 5 items, dedup, confidential format filter)
            Type clipType = asm.GetType("DynamicIslandWin.ClipboardShelfManager");
            AssertTrue(clipType != null, "ClipboardShelfManager type exists");
            if (clipType != null)
            {
                MethodInfo mSens = clipType.GetMethod("IsSensitiveFormatName", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mSens != null, "ClipboardShelfManager.IsSensitiveFormatName exists");
                if (mSens != null)
                {
                    AssertTrue((bool)mSens.Invoke(null, new object[] { "ExcludeClipboardContentFromMonitorProcessing" }),
                        "ExcludeClipboardContentFromMonitorProcessing is filtered as sensitive");
                    AssertTrue((bool)mSens.Invoke(null, new object[] { "Clipboard Viewer Ignore" }),
                        "Clipboard Viewer Ignore (KeePass/Bitwarden) is filtered as sensitive");
                    AssertFalse((bool)mSens.Invoke(null, new object[] { "UnicodeText" }),
                        "UnicodeText is allowed in clipboard shelf");
                }
                object mgr = Activator.CreateInstance(clipType);
                MethodInfo mAddText = clipType.GetMethod("AddTextEntry", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo mCount = clipType.GetMethod("GetCount", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo mClear = clipType.GetMethod("ClearAll", BindingFlags.Public | BindingFlags.Instance);
                AssertTrue(mAddText != null && mCount != null && mClear != null, "ClipboardShelfManager exposes AddTextEntry/GetCount/ClearAll");
                if (mAddText != null && mCount != null && mClear != null)
                {
                    for (int i = 1; i <= 7; i++) mAddText.Invoke(mgr, new object[] { "Note entry #" + i });
                    AssertEq(5, (int)mCount.Invoke(mgr, null), "ClipboardShelfManager caps history at 5 items");
                    mAddText.Invoke(mgr, new object[] { "Note entry #7" });
                    AssertEq(5, (int)mCount.Invoke(mgr, null), "ClipboardShelfManager deduplicates identical text");
                    mClear.Invoke(mgr, null);
                    AssertEq(0, (int)mCount.Invoke(mgr, null), "ClipboardShelfManager ClearAll empties history");
                }
            }

            // 7B. QuickNotesStore (max 6 items, toggle done, remove, JSON persistence)
            Type notesType = asm.GetType("DynamicIslandWin.QuickNotesStore");
            AssertTrue(notesType != null, "QuickNotesStore type exists");
            if (notesType != null)
            {
                string tmpNotes = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "di_test_notes_" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    object store = Activator.CreateInstance(notesType, new object[] { tmpNotes });
                    MethodInfo mAdd = notesType.GetMethod("AddNote", BindingFlags.Public | BindingFlags.Instance);
                    MethodInfo mToggle = notesType.GetMethod("ToggleDone", BindingFlags.Public | BindingFlags.Instance);
                    MethodInfo mRemove = notesType.GetMethod("RemoveAt", BindingFlags.Public | BindingFlags.Instance);
                    MethodInfo mSave = notesType.GetMethod("SaveSync", BindingFlags.Public | BindingFlags.Instance);
                    PropertyInfo pCnt = notesType.GetProperty("Count", BindingFlags.Public | BindingFlags.Instance);
                    AssertTrue(mAdd != null && mToggle != null && mRemove != null && mSave != null && pCnt != null,
                        "QuickNotesStore exposes AddNote/ToggleDone/RemoveAt/SaveSync/Count");
                    if (mAdd != null && mToggle != null && mRemove != null && mSave != null && pCnt != null)
                    {
                        for (int i = 1; i <= 8; i++) mAdd.Invoke(store, new object[] { "Task " + i });
                        AssertEq(6, (int)pCnt.GetValue(store, null), "QuickNotesStore caps checklist at 6 items");
                        mToggle.Invoke(store, new object[] { 0 });
                        mSave.Invoke(store, null);
                        object store2 = Activator.CreateInstance(notesType, new object[] { tmpNotes });
                        AssertEq(6, (int)pCnt.GetValue(store2, null), "QuickNotesStore persists and reloads from separate JSON file");
                        mRemove.Invoke(store2, new object[] { 0 });
                        AssertEq(5, (int)pCnt.GetValue(store2, null), "QuickNotesStore RemoveAt removes item");
                    }
                }
                finally { try { if (System.IO.File.Exists(tmpNotes)) System.IO.File.Delete(tmpNotes); } catch { } }
            }

            // 7C. SmartDownloadsWatcher (temp extensions, speed formatting, explorer /select)
            Type dlType = asm.GetType("DynamicIslandWin.SmartDownloadsWatcher");
            AssertTrue(dlType != null, "SmartDownloadsWatcher type exists");
            if (dlType != null)
            {
                MethodInfo mTemp = dlType.GetMethod("IsTempDownloadFile", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mExpl = dlType.GetMethod("BuildExplorerSelectArgs", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mTemp != null && mExpl != null, "SmartDownloadsWatcher exposes IsTempDownloadFile & BuildExplorerSelectArgs");
                if (mTemp != null && mExpl != null)
                {
                    AssertTrue((bool)mTemp.Invoke(null, new object[] { "installer.exe.crdownload" }), ".crdownload recognized as temp download");
                    AssertTrue((bool)mTemp.Invoke(null, new object[] { "archive.zip.part" }), ".part recognized as temp download");
                    AssertTrue((bool)mTemp.Invoke(null, new object[] { "video.mp4.opdownload" }), ".opdownload recognized as temp download");
                    AssertTrue((bool)mTemp.Invoke(null, new object[] { "file.tmp" }), ".tmp recognized as temp download");
                    AssertFalse((bool)mTemp.Invoke(null, new object[] { "setup.exe" }), "Final .exe is not temp download");
                    AssertEq("/select,\"C:\\Downloads\\file.zip\"", (string)mExpl.Invoke(null, new object[] { @"C:\Downloads\file.zip" }),
                        "BuildExplorerSelectArgs formats explorer /select argument cleanly");
                }
            }

            // 7D. AmbientGlowController (color normalization against dark/muddy/white)
            Type glowType = asm.GetType("DynamicIslandWin.AmbientGlowController");
            AssertTrue(glowType != null, "AmbientGlowController type exists");
            if (glowType != null)
            {
                MethodInfo mNorm = glowType.GetMethod("NormalizeGlowColor", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mNorm != null, "AmbientGlowController.NormalizeGlowColor exists");
                if (mNorm != null)
                {
                    System.Drawing.Color nearBlack = (System.Drawing.Color)mNorm.Invoke(null, new object[] { System.Drawing.Color.FromArgb(255, 8, 10, 12) });
                    AssertTrue(nearBlack.GetBrightness() >= 0.38f, "NormalizeGlowColor lifts near-black cover color to visible glow", "L=" + nearBlack.GetBrightness());
                    System.Drawing.Color pureWhite = (System.Drawing.Color)mNorm.Invoke(null, new object[] { System.Drawing.Color.FromArgb(255, 255, 255, 255) });
                    AssertTrue(pureWhite.GetBrightness() <= 0.78f, "NormalizeGlowColor clamps washed-out pure white", "L=" + pureWhite.GetBrightness());
                    System.Drawing.Color vividCyan = (System.Drawing.Color)mNorm.Invoke(null, new object[] { System.Drawing.Color.FromArgb(255, 34, 211, 238) });
                    AssertTrue(vividCyan.GetSaturation() >= 0.45f, "NormalizeGlowColor preserves vibrant accent saturation", "S=" + vividCyan.GetSaturation());
                }
            }

            // 7E. SystemEventsMonitor (language/CapsLock & Bluetooth battery formatting)
            Type sysEvType = asm.GetType("DynamicIslandWin.SystemEventsMonitor");
            AssertTrue(sysEvType != null, "SystemEventsMonitor type exists");
            if (sysEvType != null)
            {
                MethodInfo mLang = sysEvType.GetMethod("FormatLayoutPill", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mCaps = sysEvType.GetMethod("FormatCapsLockPill", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mBt = sysEvType.GetMethod("FormatBluetoothPill", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mLang != null && mCaps != null && mBt != null, "SystemEventsMonitor exposes pill formatting helpers");
                if (mLang != null && mCaps != null && mBt != null)
                {
                    string sLang = (string)mLang.Invoke(null, new object[] { "RU" });
                    AssertTrue(sLang.Contains("RU"), "FormatLayoutPill contains layout code", sLang);
                    string sCaps = (string)mCaps.Invoke(null, new object[] { true });
                    AssertTrue(sCaps.Contains("Caps Lock") && sCaps.Contains("ВКЛ"), "FormatCapsLockPill formats Caps Lock ON", sCaps);
                    string sBt = (string)mBt.Invoke(null, new object[] { "AirPods Pro", true, 85 });
                    AssertTrue(sBt.Contains("AirPods Pro") && sBt.Contains("85%"), "FormatBluetoothPill includes device name and battery %", sBt);
                }
            }

            // 7F. GameOverlayProfileManager (auto-detection, manual override, disable, ETW admin gate)
            Type gpType = asm.GetType("DynamicIslandWin.GameOverlayProfileManager");
            AssertTrue(gpType != null, "GameOverlayProfileManager type exists");
            if (gpType != null && cfgType != null)
            {
                MethodInfo mAuto = gpType.GetMethod("GuessPresetForExe", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mResolve = gpType.GetMethod("ResolveEffectiveProfile", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mUpsert = gpType.GetMethod("UpsertProfileTransform", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mAuto != null && mResolve != null && mUpsert != null,
                    "GameOverlayProfileManager exposes GuessPresetForExe/ResolveEffectiveProfile/UpsertProfileTransform");
                if (mAuto != null && mResolve != null && mUpsert != null)
                {
                    AssertEq("Шутер / Онлайн", (string)mAuto.Invoke(null, new object[] { "cs2.exe" }), "cs2.exe auto-detects as Шутер / Онлайн");
                    AssertEq("Сингл / Сюжет", (string)mAuto.Invoke(null, new object[] { "Cyberpunk2077.exe" }), "Cyberpunk2077.exe auto-detects as Сингл / Сюжет");

                    object cfgG = Activator.CreateInstance(cfgType);
                    mUpsert.Invoke(null, new object[] { cfgG, "cs2.exe", true, 40, 12, 75 });
                    object prof = mResolve.Invoke(null, new object[] { "cs2.exe", cfgG });
                    AssertTrue(prof != null, "ResolveEffectiveProfile returns valid profile for cs2.exe");
                    if (prof != null)
                    {
                        AssertEq(75, (int)prof.GetType().GetProperty("opacity_pct").GetValue(prof, null),
                            "Per-game RAlt opacity saves and resolves specifically for cs2.exe");
                        AssertEq(40, (int)prof.GetType().GetProperty("pos_x").GetValue(prof, null),
                            "Per-game RAlt pos_x saves and resolves specifically for cs2.exe");
                    }
                    // Different game keeps default opacity (100), not cs2.exe's 75!
                    object profOther = mResolve.Invoke(null, new object[] { "Cyberpunk2077.exe", cfgG });
                    if (profOther != null)
                    {
                        AssertEq(100, (int)profOther.GetType().GetProperty("opacity_pct").GetValue(profOther, null),
                            "Per-game profile for cs2.exe does not leak to Cyberpunk2077.exe");
                    }
                }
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
