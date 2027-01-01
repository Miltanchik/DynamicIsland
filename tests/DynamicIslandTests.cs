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
                    mClear.Invoke(mgr, new object[] { true });
                    AssertEq(0, (int)mCount.Invoke(mgr, null), "ClipboardShelfManager ClearAll empties history");
                }
            }

            // 7B. QuickNotesStore (max 20 items, cap returns false without silent delete, edit/move/clear-done, JSON persistence)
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
                    MethodInfo mEdit = notesType.GetMethod("EditNote", BindingFlags.Public | BindingFlags.Instance);
                    MethodInfo mTop = notesType.GetMethod("MoveToTop", BindingFlags.Public | BindingFlags.Instance);
                    MethodInfo mClrDone = notesType.GetMethod("ClearCompleted", BindingFlags.Public | BindingFlags.Instance);
                    MethodInfo mSave = notesType.GetMethod("SaveSync", BindingFlags.Public | BindingFlags.Instance);
                    PropertyInfo pCnt = notesType.GetProperty("Count", BindingFlags.Public | BindingFlags.Instance);
                    AssertTrue(mAdd != null && mToggle != null && mRemove != null && mSave != null && pCnt != null && mEdit != null && mTop != null && mClrDone != null,
                        "QuickNotesStore exposes AddNote/ToggleDone/RemoveAt/EditNote/MoveToTop/ClearCompleted/SaveSync/Count");
                    if (mAdd != null && mToggle != null && mRemove != null && mSave != null && pCnt != null && mEdit != null && mTop != null && mClrDone != null)
                    {
                        for (int i = 1; i <= 20; i++)
                            AssertTrue((bool)mAdd.Invoke(store, new object[] { "Task " + i }), "QuickNotesStore AddNote accepts item #" + i);
                        AssertEq(20, (int)pCnt.GetValue(store, null), "QuickNotesStore caps checklist at 20 items");
                        AssertFalse((bool)mAdd.Invoke(store, new object[] { "Task 21 overflow" }), "QuickNotesStore AddNote returns false at cap 20 (no silent deletion)");
                        AssertEq(20, (int)pCnt.GetValue(store, null), "QuickNotesStore count remains 20 after cap rejection");
                        AssertTrue((bool)mEdit.Invoke(store, new object[] { 0, "Edited Task 20" }), "QuickNotesStore EditNote updates text");
                        AssertTrue((bool)mTop.Invoke(store, new object[] { 5 }), "QuickNotesStore MoveToTop moves note to top");
                        mToggle.Invoke(store, new object[] { 0 });
                        mToggle.Invoke(store, new object[] { 1 });
                        mSave.Invoke(store, null);
                        object store2 = Activator.CreateInstance(notesType, new object[] { tmpNotes });
                        AssertEq(20, (int)pCnt.GetValue(store2, null), "QuickNotesStore persists and reloads 20 items from separate JSON file");
                        int cleared = (int)mClrDone.Invoke(store2, null);
                        AssertEq(2, cleared, "QuickNotesStore ClearCompleted removes only completed notes");
                        AssertEq(18, (int)pCnt.GetValue(store2, null), "QuickNotesStore has 18 remaining notes after ClearCompleted");
                        mRemove.Invoke(store2, new object[] { 0 });
                        AssertEq(17, (int)pCnt.GetValue(store2, null), "QuickNotesStore RemoveAt removes item");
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

            // =========================================================================
            // 8. v4.0.1 SPEC TESTS (Background Likes Fix + 5 New Modules)
            // =========================================================================
            if (cfgType != null)
            {
                object cfg401 = Activator.CreateInstance(cfgType);
                AssertTrue(cfgType.GetProperty("enable_notif_interceptor") != null, "Config v4.0.1 has enable_notif_interceptor");
                AssertTrue(cfgType.GetProperty("notif_hide_fullscreen") != null, "Config v4.0.1 has notif_hide_fullscreen");
                AssertTrue(cfgType.GetProperty("notif_hold_ms") != null, "Config v4.0.1 has notif_hold_ms");
                AssertTrue(cfgType.GetProperty("notif_whitelist") != null, "Config v4.0.1 has notif_whitelist");
                AssertTrue(cfgType.GetProperty("enable_quick_calc") != null, "Config v4.0.1 has enable_quick_calc");
                AssertTrue(cfgType.GetProperty("pomodoro_break_minutes") != null, "Config v4.0.1 has pomodoro_break_minutes");
                AssertTrue(cfgType.GetProperty("enable_pomodoro_outline") != null, "Config v4.0.1 has enable_pomodoro_outline");
                AssertTrue(cfgType.GetProperty("pomodoro_auto_cycle") != null, "Config v4.0.1 has pomodoro_auto_cycle");
                AssertTrue(cfgType.GetProperty("enable_shutdown_timer") != null, "Config v4.0.1 has enable_shutdown_timer");
                AssertTrue(cfgType.GetProperty("center_idle_clock") != null, "Config v4.0.1 has center_idle_clock");
                if (cfgType.GetProperty("pomodoro_break_minutes") != null)
                    AssertEq(5, (int)cfgType.GetProperty("pomodoro_break_minutes").GetValue(cfg401, null), "pomodoro_break_minutes defaults to 5");
                if (cfgType.GetProperty("center_idle_clock") != null)
                    AssertTrue((bool)cfgType.GetProperty("center_idle_clock").GetValue(cfg401, null), "center_idle_clock defaults to true");
                if (cfgType.GetProperty("enable_pomodoro_outline") != null)
                    AssertTrue((bool)cfgType.GetProperty("enable_pomodoro_outline").GetValue(cfg401, null), "enable_pomodoro_outline defaults to true");
            }

            // 8A. Background Like-Sync helpers (multi-artist token extraction + DEFERRED_DOM backoff)
            Type favType = asm.GetType("DynamicIslandWin.PlayerFavoriteEngine");
            AssertTrue(favType != null, "PlayerFavoriteEngine type exists");
            if (favType != null)
            {
                MethodInfo mArt = favType.GetMethod("ExtractArtistTokens", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mBack = favType.GetMethod("ShouldBackoffDeferredDom", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mArt != null && mBack != null, "PlayerFavoriteEngine exposes ExtractArtistTokens & ShouldBackoffDeferredDom");
                if (mArt != null)
                {
                    string[] toks = (string[])mArt.Invoke(null, new object[] { "LIZER, Highself feat. COLD CARTI" });
                    AssertTrue(toks != null && toks.Length >= 3, "ExtractArtistTokens splits multi-artist SMTC string into individual tokens");
                }
                if (mBack != null)
                {
                    AssertFalse((bool)mBack.Invoke(null, new object[] { 1 }), "1st DEFERRED_DOM does not back off");
                    AssertFalse((bool)mBack.Invoke(null, new object[] { 2 }), "2nd DEFERRED_DOM does not back off");
                    AssertTrue((bool)mBack.Invoke(null, new object[] { 3 }), "3rd+ consecutive DEFERRED_DOM triggers backoff");
                }
                MethodInfo mStale = favType.GetMethod("IsDomStaleForTrack", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mAntiOcc = favType.GetMethod("HasAntiOcclusionFlags", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mNorm = favType.GetMethod("NormalizeProbeTextPublic", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mStale != null && mAntiOcc != null && mNorm != null,
                    "PlayerFavoriteEngine exposes IsDomStaleForTrack, HasAntiOcclusionFlags & NormalizeProbeTextPublic");
                if (mStale != null)
                {
                    AssertTrue((bool)mStale.Invoke(null, new object[] { true, "индикатор", false, false }),
                        "Chromium player with unmatched titleProbe is ALWAYS stale (prevents foreground false READ)");
                    AssertFalse((bool)mStale.Invoke(null, new object[] { true, "индикатор", true, false }),
                        "Chromium player with matched titleProbe is live");
                    AssertFalse((bool)mStale.Invoke(null, new object[] { false, "track", false, false }),
                        "Non-Chromium player does not use Chromium DOM staleness guard");
                }
                if (mAntiOcc != null)
                {
                    AssertFalse((bool)mAntiOcc.Invoke(null, new object[] { "\"C:\\YandexMusic\\Яндекс Музыка.exe\"" }),
                        "Default Yandex Music command line detected as missing anti-occlusion flags");
                    AssertTrue((bool)mAntiOcc.Invoke(null, new object[] { "\"C:\\YandexMusic\\Яндекс Музыка.exe\" --disable-features=CalculateNativeWinOcclusion" }),
                        "CalculateNativeWinOcclusion flag detected properly");
                    AssertTrue((bool)mAntiOcc.Invoke(null, new object[] { "spotify.exe --disable-backgrounding-occluded-windows" }),
                        "disable-backgrounding-occluded-windows flag detected properly");
                }
                if (mNorm != null)
                {
                    AssertEq("еж", (string)mNorm.Invoke(null, new object[] { "«Ёж»" }),
                        "NormalizeProbeTextPublic strips guillemets and folds ё->е");
                }
            }

            // 8B. NotificationInterceptorService (whitelist matching, XML toast parsing, dedupe)
            Type notifType = asm.GetType("DynamicIslandWin.NotificationInterceptorService");
            AssertTrue(notifType != null, "NotificationInterceptorService type exists");
            if (notifType != null)
            {
                MethodInfo mWl = notifType.GetMethod("MatchesWhitelist", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mXml = notifType.GetMethod("TryParseToastXml", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mWl != null && mXml != null, "NotificationInterceptorService exposes MatchesWhitelist & TryParseToastXml");
                if (mWl != null)
                {
                    var wl = new System.Collections.Generic.List<string> { "telegram", "discord", "steam" };
                    AssertTrue((bool)mWl.Invoke(null, new object[] { "Telegram.TelegramDesktop", wl }), "Telegram Desktop matches whitelist");
                    AssertTrue((bool)mWl.Invoke(null, new object[] { "AyuGram.exe", wl }), "AyuGram alias matches telegram whitelist");
                    AssertTrue((bool)mWl.Invoke(null, new object[] { "com.squirrel.Discord.Discord", wl }), "Discord matches whitelist");
                    AssertTrue((bool)mWl.Invoke(null, new object[] { "Steam", wl }), "Steam matches whitelist");
                    AssertFalse((bool)mWl.Invoke(null, new object[] { "Windows.Defender.Security", wl }), "Unlisted app rejected by whitelist");
                }
                if (mXml != null)
                {
                    object[] xmlArgs = new object[] { "<toast><visual><binding template=\"ToastGeneric\"><text>Иван &amp; Ко</text><text>Го в катку &lt;5 мин&gt;</text></binding></visual></toast>", null, null };
                    bool parsed = (bool)mXml.Invoke(null, xmlArgs);
                    AssertTrue(parsed, "TryParseToastXml parses valid Windows toast XML");
                    AssertEq("Иван & Ко", (string)xmlArgs[1], "TryParseToastXml decodes XML entities in title");
                    AssertEq("Го в катку <5 мин>", (string)xmlArgs[2], "TryParseToastXml decodes XML entities in preview text");
                }
            }

            // 8C. QuickCalcEngine (math, Russian decimal comma, percentages, units, currency)
            Type calcType = asm.GetType("DynamicIslandWin.QuickCalcEngine");
            AssertTrue(calcType != null, "QuickCalcEngine type exists");
            if (calcType != null)
            {
                MethodInfo mEval = calcType.GetMethod("TryEvaluate", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mEval != null, "QuickCalcEngine.TryEvaluate exists");
                if (mEval != null)
                {
                    object[] a1 = new object[] { "1450 * 0.85", null, null };
                    AssertTrue((bool)mEval.Invoke(null, a1) && ((string)a1[1]).Contains("1232.5"), "QuickCalc evaluates 1450 * 0.85 = 1232.5", (string)a1[1]);

                    object[] a2 = new object[] { "(10 + 5) * 2^3", null, null };
                    AssertTrue((bool)mEval.Invoke(null, a2) && (string)a2[1] == "120", "QuickCalc evaluates (10 + 5) * 2^3 = 120", (string)a2[1]);

                    object[] a3 = new object[] { "1450 * 0,85", null, null };
                    AssertTrue((bool)mEval.Invoke(null, a3) && ((string)a3[1]).Contains("1232.5"), "QuickCalc supports Russian decimal comma", (string)a3[1]);

                    object[] a4 = new object[] { "200 + 15%", null, null };
                    AssertTrue((bool)mEval.Invoke(null, a4) && (string)a4[1] == "230", "QuickCalc evaluates 200 + 15% = 230", (string)a4[1]);

                    object[] a5 = new object[] { "100 см в дюймы", null, null };
                    AssertTrue((bool)mEval.Invoke(null, a5) && ((string)a5[1]).Contains("39.37"), "QuickCalc converts 100 cm to ~39.37 in", (string)a5[1]);

                    object[] a6 = new object[] { "2048 мб в гб", null, null };
                    AssertTrue((bool)mEval.Invoke(null, a6) && ((string)a6[1]).StartsWith("2 "), "QuickCalc converts 2048 MB to 2 GB", (string)a6[1]);

                    object[] a7 = new object[] { "50 usd", null, null };
                    AssertTrue((bool)mEval.Invoke(null, a7) && ((string)a7[1]).Contains("RUB"), "QuickCalc converts '50 usd' to RUB", (string)a7[1]);

                    object[] a8 = new object[] { "10 / 0", null, null };
                    AssertFalse((bool)mEval.Invoke(null, a8), "QuickCalc safely rejects division by zero");

                    object[] a9 = new object[] { "-2^2", null, null };
                    AssertTrue((bool)mEval.Invoke(null, a9) && (string)a9[1] == "-4", "QuickCalc evaluates -2^2 = -4 (power binds tighter than unary minus)", (string)a9[1]);

                    object[] a10 = new object[] { "(-2)^2", null, null };
                    AssertTrue((bool)mEval.Invoke(null, a10) && (string)a10[1] == "4", "QuickCalc evaluates (-2)^2 = 4", (string)a10[1]);

                    object[] a11 = new object[] { "200 + (10 + 5)%", null, null };
                    AssertTrue((bool)mEval.Invoke(null, a11) && (string)a11[1] == "230", "QuickCalc evaluates 200 + (10 + 5)% = 230", (string)a11[1]);

                    object[] a12 = new object[] { "50%", null, null };
                    AssertTrue((bool)mEval.Invoke(null, a12) && (string)a12[1] == "0.5", "QuickCalc evaluates standalone 50% = 0.5", (string)a12[1]);

                    object[] a13 = new object[] { "$50", null, null };
                    AssertTrue((bool)mEval.Invoke(null, a13) && ((string)a13[1]).Contains("RUB"), "QuickCalc converts leading currency symbol $50 to RUB", (string)a13[1]);

                    object[] a14 = new object[] { "100 eur->rub", null, null };
                    AssertTrue((bool)mEval.Invoke(null, a14) && ((string)a14[1]).Contains("RUB"), "QuickCalc supports spaceless arrow '100 eur->rub'", (string)a14[1]);

                    object[] a15 = new object[] { "10 % -3", null, null };
                    AssertTrue((bool)mEval.Invoke(null, a15) && (string)a15[1] == "1", "QuickCalc treats '10 % -3' as modulo = 1", (string)a15[1]);
                }
            }

            // 8D. ShutdownTimerService (presets, 60s warning, cancel, after-downloads mode)
            Type shutType = asm.GetType("DynamicIslandWin.ShutdownTimerService");
            AssertTrue(shutType != null, "ShutdownTimerService type exists");
            if (shutType != null)
            {
                object svc = Activator.CreateInstance(shutType);
                MethodInfo mSched = shutType.GetMethod("ScheduleMinutes", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo mSchedDl = shutType.GetMethod("ScheduleAfterDownloads", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo mTick = shutType.GetMethod("TickOneSecond", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo mCancel = shutType.GetMethod("Cancel", BindingFlags.Public | BindingFlags.Instance);
                PropertyInfo pAct = shutType.GetProperty("IsActive", BindingFlags.Public | BindingFlags.Instance);
                PropertyInfo pWarn = shutType.GetProperty("IsWarningPhase", BindingFlags.Public | BindingFlags.Instance);
                PropertyInfo pRem = shutType.GetProperty("RemainingSeconds", BindingFlags.Public | BindingFlags.Instance);
                AssertTrue(mSched != null && mSchedDl != null && mTick != null && mCancel != null && pAct != null && pWarn != null && pRem != null,
                    "ShutdownTimerService exposes ScheduleMinutes/ScheduleAfterDownloads/TickOneSecond/Cancel");
                if (mSched != null && mTick != null && mCancel != null)
                {
                    mSched.Invoke(svc, new object[] { 1 });
                    AssertTrue((bool)pAct.GetValue(svc, null), "ShutdownTimerService active after ScheduleMinutes(1)");
                    AssertEq(60, (int)pRem.GetValue(svc, null), "ScheduleMinutes(1) sets 60 seconds");
                    AssertTrue((bool)pWarn.GetValue(svc, null), "60 seconds enters 60s warning phase");
                    bool execNow = (bool)mTick.Invoke(svc, new object[] { false });
                    AssertFalse(execNow, "Tick at 60s->59s does not trigger shutdown yet");
                    AssertEq(59, (int)pRem.GetValue(svc, null), "Tick decrements remaining seconds to 59");
                    mCancel.Invoke(svc, null);
                    AssertFalse((bool)pAct.GetValue(svc, null), "Cancel clears ShutdownTimerService");

                    // After-downloads mode: waits while active, starts 60s warning once downloads finish
                    mSchedDl.Invoke(svc, null);
                    mTick.Invoke(svc, new object[] { true }); // saw active download
                    AssertFalse((bool)pWarn.GetValue(svc, null), "After-downloads stays waiting while download is active");
                    mTick.Invoke(svc, new object[] { false }); // download finished!
                    AssertTrue((bool)pWarn.GetValue(svc, null), "After-downloads enters 60s warning countdown after download completes");
                    mCancel.Invoke(svc, null);

                    // Debounced after-downloads mode: requires quiet streak & aborts warning if download resumes!
                    MethodInfo mTickDeb = shutType.GetMethod("TickOneSecondDebounced", BindingFlags.Public | BindingFlags.Instance);
                    AssertTrue(mTickDeb != null, "ShutdownTimerService exposes TickOneSecondDebounced");
                    if (mTickDeb != null)
                    {
                        mSchedDl.Invoke(svc, null);
                        mTickDeb.Invoke(svc, new object[] { true, 3 });
                        mTickDeb.Invoke(svc, new object[] { false, 3 });
                        mTickDeb.Invoke(svc, new object[] { false, 3 });
                        AssertFalse((bool)pWarn.GetValue(svc, null), "Debounced after-downloads does not trigger before quiet streak completes");
                        mTickDeb.Invoke(svc, new object[] { false, 3 });
                        AssertTrue((bool)pWarn.GetValue(svc, null), "Debounced after-downloads enters 60s warning after full quiet streak");
                        mTickDeb.Invoke(svc, new object[] { true, 3 }); // download resumed during 60s warning!
                        AssertFalse((bool)pWarn.GetValue(svc, null), "Download resume during 60s warning aborts warning back to waiting state");
                        mCancel.Invoke(svc, null);
                    }
                }
            }

            // 8E. v4.0.2 New-Track Like Sync & Live Currency Rates (CBR + ER-API + Timestamped Cache)
            if (favType != null)
            {
                MethodInfo mBarCons = favType.GetMethod("IsPlayerBarTrackConsistent", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mSchedMs = favType.GetMethod("GetTrackVerificationScheduleMs", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mStopBurst = favType.GetMethod("ShouldStopVerificationBurst", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mBarCons != null, "PlayerFavoriteEngine.IsPlayerBarTrackConsistent exists");
                AssertTrue(mSchedMs != null, "PlayerFavoriteEngine.GetTrackVerificationScheduleMs exists");
                AssertTrue(mStopBurst != null, "PlayerFavoriteEngine.ShouldStopVerificationBurst exists");

                if (mBarCons != null)
                {
                    AssertTrue((bool)mBarCons.Invoke(null, new object[] { "", "новый трек", new string[] { "artist" } }),
                        "Empty PlayerBar hint does not false-reject DOM match");
                    AssertTrue((bool)mBarCons.Invoke(null, new object[] { "Альбом Красивое Зло / ДИНАСТИЯ", "династия", new string[] { "villian", "madk1d" } }),
                        "Matching PlayerBar hint passes consistency check");
                    AssertFalse((bool)mBarCons.Invoke(null, new object[] { "Сингл Старый Трек / oldartist", "новый трек", new string[] { "newartist" } }),
                        "Stale old-track PlayerBar hint is rejected so old heart state is never read");
                    AssertTrue((bool)mBarCons.Invoke(null, new object[] { "Сингл L / rocket", "l", new string[] { "rocket" } }),
                        "Short (<4 char) track title with artist token passes PlayerBar consistency check");
                    AssertTrue((bool)mBarCons.Invoke(null, new object[] { "Альбом KIDSCRY2DAY / XS", "xs", new string[] { "onda andar" } }),
                        "Short (<4 char) VibePlayerBar album+title without artist node passes consistency check (XS)");
                    AssertTrue((bool)mBarCons.Invoke(null, new object[] { "Альбом Вы попали на мой район / Эхо", "эхо", new string[] { "зараза" } }),
                        "Short (<4 char) Russian VibePlayerBar title without artist node passes consistency check (Эхо)");
                    AssertFalse((bool)mBarCons.Invoke(null, new object[] { "Сингл Love Story / other", "l", new string[] { "rocket" } }),
                        "Short (<4 char) track title does not false-match unrelated word prefix in PlayerBar");
                }

                // 8F. PlayerCdpBridge + InstalledMusicPlayerDiscovery bg-sync flags tests
                Type cdpType = asm.GetType("DynamicIslandWin.PlayerCdpBridge");
                AssertTrue(cdpType != null, "PlayerCdpBridge type exists");
                if (cdpType != null)
                {
                    MethodInfo mMatch = cdpType.GetMethod("IsCdpTitleMatch", BindingFlags.Public | BindingFlags.Static);
                    MethodInfo mParse = cdpType.GetMethod("TryParseCdpEvalJson", BindingFlags.Public | BindingFlags.Static);
                    AssertTrue(mMatch != null && mParse != null, "PlayerCdpBridge exposes IsCdpTitleMatch & TryParseCdpEvalJson");
                    if (mMatch != null)
                    {
                        AssertTrue((bool)mMatch.Invoke(null, new object[] { "XS", "XS" }), "CDP title match handles 2-char title XS");
                        AssertTrue((bool)mMatch.Invoke(null, new object[] { "Эхо", "эхо" }), "CDP title match handles 3-char Cyrillic title Эхо");
                        AssertTrue((bool)mMatch.Invoke(null, new object[] { "ВКУС ЯДА (feat. IROH)", "ВКУС ЯДА" }), "CDP title match handles feat. suffix");
                        AssertFalse((bool)mMatch.Invoke(null, new object[] { "POLUBOG FLOW", "Night Mode" }), "CDP title match rejects mismatched track");
                    }
                    if (mParse != null)
                    {
                        object[] pa1 = new object[] { "{\"ok\":true,\"title\":\"XS\",\"liked\":true,\"btnFound\":true}", false, null, false };
                        AssertTrue((bool)mParse.Invoke(null, pa1) && (bool)pa1[1] && (string)pa1[2] == "XS" && (bool)pa1[3],
                            "TryParseCdpEvalJson parses valid liked=true CDP payload");
                        object[] pa2 = new object[] { "{\"ok\":true,\"title\":\"Night Mode\",\"liked\":false,\"btnFound\":true}", true, null, false };
                        AssertTrue((bool)mParse.Invoke(null, pa2) && !(bool)pa2[1],
                            "TryParseCdpEvalJson parses valid liked=false CDP payload");
                        object[] pa3 = new object[] { "{\"ok\":false,\"title\":\"\",\"liked\":null,\"btnFound\":false}", false, null, false };
                        AssertFalse((bool)mParse.Invoke(null, pa3),
                            "TryParseCdpEvalJson safely rejects ok=false payload");
                    }
                }

                Type discType = asm.GetType("DynamicIslandWin.InstalledMusicPlayerDiscovery");
                AssertTrue(discType != null, "InstalledMusicPlayerDiscovery type exists");
                if (discType != null)
                {
                    MethodInfo mAppFlags = discType.GetMethod("AppendChromiumBgSyncFlags", BindingFlags.Public | BindingFlags.Static);
                    AssertTrue(mAppFlags != null, "InstalledMusicPlayerDiscovery.AppendChromiumBgSyncFlags exists");
                    if (mAppFlags != null)
                    {
                        string f1 = (string)mAppFlags.Invoke(null, new object[] { "" });
                        AssertTrue(f1.Contains("CalculateNativeWinOcclusion") && f1.Contains("--remote-debugging-port=19222") && f1.Contains("--remote-debugging-address=127.0.0.1"),
                            "AppendChromiumBgSyncFlags adds anti-occlusion and localhost CDP 19222 flags");
                        string f2 = (string)mAppFlags.Invoke(null, new object[] { f1 });
                        AssertEq(f1, f2, "AppendChromiumBgSyncFlags is idempotent (no duplicate flags)");
                    }
                }

                if (mSchedMs != null)
                {
                    int[] sched = (int[])mSchedMs.Invoke(null, null);
                    AssertTrue(sched != null && sched.Length == 4 && sched[0] == 300 && sched[1] == 800 && sched[2] == 1800 && sched[3] == 3000,
                        "New-track verification schedule runs at 300 -> 800 -> 1800 -> 3000 ms");
                }

                if (mStopBurst != null)
                {
                    AssertFalse((bool)mStopBurst.Invoke(null, new object[] { 1, false, false }),
                        "Verification burst never stops when track has no confirmed session state");
                    AssertFalse((bool)mStopBurst.Invoke(null, new object[] { 2, true, false }),
                        "Verification burst NEVER aborts early on 'false' (continues through 1800/3000ms for delayed React heart hydration)");
                    AssertTrue((bool)mStopBurst.Invoke(null, new object[] { 1, true, true }),
                        "Verification burst stops immediately once player confirms IsLiked == true");
                }
            }

            if (calcType != null)
            {
                MethodInfo mCbr = calcType.GetMethod("TryParseCbrDailyJson", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mEr = calcType.GetMethod("TryParseErApiJson", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mSerFx = calcType.GetMethod("SerializeFxCacheJson", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mLoadFx = calcType.GetMethod("TryLoadFxCacheJson", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mCbr != null, "QuickCalcEngine.TryParseCbrDailyJson exists");
                AssertTrue(mEr != null, "QuickCalcEngine.TryParseErApiJson exists");
                AssertTrue(mSerFx != null && mLoadFx != null, "QuickCalcEngine FX cache serialize/load helpers exist");

                if (mCbr != null)
                {
                    string sampleCbr = "{\"Date\":\"2026-12-25T11:30:00+03:00\",\"Valute\":{" +
                        "\"USD\":{\"CharCode\":\"USD\",\"Nominal\":1,\"Value\":81.904}," +
                        "\"EUR\":{\"CharCode\":\"EUR\",\"Nominal\":1,\"Value\":87.5963}," +
                        "\"KZT\":{\"CharCode\":\"KZT\",\"Nominal\":100,\"Value\":17.8351}," +
                        "\"CNY\":{\"CharCode\":\"CNY\",\"Nominal\":1,\"Value\":12.2364}," +
                        "\"GBP\":{\"CharCode\":\"GBP\",\"Nominal\":1,\"Value\":104.75}," +
                        "\"BYN\":{\"CharCode\":\"BYN\",\"Nominal\":1,\"Value\":27.29}}}";
                    object[] cbrArgs = new object[] { sampleCbr, null, null };
                    bool okCbr = (bool)mCbr.Invoke(null, cbrArgs);
                    AssertTrue(okCbr, "TryParseCbrDailyJson parses CBR daily_json.js");
                    var cbrRates = cbrArgs[1] as System.Collections.Generic.Dictionary<string, double>;
                    AssertTrue(cbrRates != null && Math.Abs(cbrRates["RUB"] - 81.904) < 0.001, "CBR parser sets exact RUB per USD (81.904)");
                    double expectedKztPerUsd = 81.904 / (17.8351 / 100.0);
                    AssertTrue(cbrRates != null && Math.Abs(cbrRates["KZT"] - expectedKztPerUsd) < 0.01, "CBR parser respects Nominal=100 for KZT (~459.23)");
                    double expectedEurPerUsd = 81.904 / 87.5963;
                    AssertTrue(cbrRates != null && Math.Abs(cbrRates["EUR"] - expectedEurPerUsd) < 0.0001, "CBR parser computes exact EUR/USD cross-rate");
                    AssertEq("2026-12-25T11:30:00+03:00", (string)cbrArgs[2], "CBR parser extracts official Date");
                }

                if (mEr != null)
                {
                    string sampleEr = "{\"result\":\"success\",\"time_last_update_utc\":\"Fri, 25 Dec 2026 00:02:31 +0000\",\"rates\":{\"USD\":1,\"RUB\":82.39,\"EUR\":0.934,\"KZT\":458.74,\"CNY\":6.69,\"GBP\":0.782}}";
                    object[] erArgs = new object[] { sampleEr, null, null };
                    bool okEr = (bool)mEr.Invoke(null, erArgs);
                    AssertTrue(okEr, "TryParseErApiJson parses open.er-api.com fallback JSON");
                    var erRates = erArgs[1] as System.Collections.Generic.Dictionary<string, double>;
                    AssertTrue(erRates != null && Math.Abs(erRates["KZT"] - 458.74) < 0.01 && Math.Abs(erRates["RUB"] - 82.39) < 0.01,
                        "ER-API parser extracts KZT and RUB rates accurately");
                }

                if (mSerFx != null && mLoadFx != null)
                {
                    var dictIn = new System.Collections.Generic.Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
                    {
                        { "USD", 1.0 }, { "RUB", 81.904 }, { "EUR", 0.935 }, { "KZT", 459.23 }, { "CNY", 6.69 }
                    };
                    DateTime stamp = new DateTime(2026, 12, 25, 20, 15, 0, DateTimeKind.Utc);
                    string jsonCache = (string)mSerFx.Invoke(null, new object[] { dictIn, stamp, "CBR", "2026-12-25T11:30:00+03:00" });
                    AssertTrue(!string.IsNullOrEmpty(jsonCache) && jsonCache.Contains("updated_utc") && jsonCache.Contains("CBR"),
                        "SerializeFxCacheJson embeds updated_utc and source metadata");

                    object[] loadArgs = new object[] { jsonCache, null, null, null };
                    bool okLoad = (bool)mLoadFx.Invoke(null, loadArgs);
                    AssertTrue(okLoad, "TryLoadFxCacheJson loads timestamped FX cache");
                    var dictOut = loadArgs[1] as System.Collections.Generic.Dictionary<string, double>;
                    DateTime loadedUtc = (DateTime)loadArgs[2];
                    AssertTrue(dictOut != null && Math.Abs(dictOut["RUB"] - 81.904) < 0.001 && Math.Abs(dictOut["KZT"] - 459.23) < 0.01,
                        "Loaded FX cache preserves exact RUB and KZT values");
                    AssertTrue(Math.Abs((loadedUtc - stamp).TotalSeconds) < 2.0, "Loaded FX cache restores exact updated_utc timestamp");
                    AssertEq("CBR", (string)loadArgs[3], "Loaded FX cache restores source name");

                    // Legacy flat JSON compatibility (loads rates offline, but returns DateTime.MinValue so live refresh runs)
                    object[] legacyArgs = new object[] { "{\"USD\":1,\"RUB\":85.1,\"EUR\":0.93,\"KZT\":470.0}", null, null, null };
                    bool okLegacy = (bool)mLoadFx.Invoke(null, legacyArgs);
                    AssertTrue(okLegacy && (DateTime)legacyArgs[2] == DateTime.MinValue,
                        "Legacy flat fx_rates.json loads offline rates while marking timestamp stale for immediate live upgrade");
                }

                // Russian temperature units and 100% validation of every interactive calculator help example chip
                MethodInfo mEval2 = calcType.GetMethod("TryEvaluate", BindingFlags.Public | BindingFlags.Static);
                if (mEval2 != null)
                {
                    object[] tRu = new object[] { "100 ф в с", null, null };
                    AssertTrue((bool)mEval2.Invoke(null, tRu) && ((string)tRu[1]).Contains("37.78"), "QuickCalc supports Russian temperature '100 ф в с'", (string)tRu[1]);

                    Type helpType = asm.GetType("DynamicIslandWin.CalcHelpSheetRenderer");
                    AssertTrue(helpType != null, "CalcHelpSheetRenderer type exists");
                    if (helpType != null)
                    {
                        MethodInfo mEx = helpType.GetMethod("GetAllInteractiveExamples", BindingFlags.Public | BindingFlags.Static);
                        AssertTrue(mEx != null, "CalcHelpSheetRenderer.GetAllInteractiveExamples exists");
                        if (mEx != null)
                        {
                            string[] examples = (string[])mEx.Invoke(null, null);
                            AssertTrue(examples != null && examples.Length >= 12, "Calculator help exposes at least 12 interactive examples");
                            if (examples != null)
                            {
                                for (int ei = 0; ei < examples.Length; ei++)
                                {
                                    object[] ea = new object[] { examples[ei], null, null };
                                    bool okEx = (bool)mEval2.Invoke(null, ea);
                                    AssertTrue(okEx && !string.IsNullOrEmpty((string)ea[1]),
                                        "Interactive calculator example evaluates cleanly: " + examples[ei], (string)ea[1]);
                                }
                            }
                        }
                    }
                }
            }

            // -----------------------------------------------------------------
            // 18. WinRT SMTC Session Lifecycle, PlaybackType & Heap-Safety Guards (v4.0.3)
            // -----------------------------------------------------------------
            Type smtcCtrlType = asm.GetType("DynamicIslandWin.MultiPlayerMediaController");
            AssertTrue(smtcCtrlType != null, "MultiPlayerMediaController type exists");
            if (smtcCtrlType != null)
            {
                MethodInfo mRefresh = smtcCtrlType.GetMethod("ShouldRefreshSmtcSessionList", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mApplyPt = smtcCtrlType.GetMethod("ApplyPlaybackTypeValue", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mUnwireAll = smtcCtrlType.GetMethod("UnwireAllSmtcSessions", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mPureMusic = smtcCtrlType.GetMethod("IsPureMusicOnlyApp", BindingFlags.Public | BindingFlags.Static | BindingFlags.NonPublic);
                AssertTrue(mRefresh != null, "MultiPlayerMediaController.ShouldRefreshSmtcSessionList exists");
                AssertTrue(mApplyPt != null, "MultiPlayerMediaController.ApplyPlaybackTypeValue exists");
                AssertTrue(mUnwireAll != null, "MultiPlayerMediaController.UnwireAllSmtcSessions exists");

                if (mRefresh != null)
                {
                    AssertTrue((bool)mRefresh.Invoke(null, new object[] { true, 2, 1000, 1500, false }),
                        "Dirty SMTC session list triggers immediate GetSessions rebuild");
                    AssertTrue((bool)mRefresh.Invoke(null, new object[] { false, 0, 1000, 1500, false }),
                        "Empty SMTC session cache triggers GetSessions rebuild");
                    AssertTrue((bool)mRefresh.Invoke(null, new object[] { false, 2, 1000, 1500, true }),
                        "Side-effect-free probe triggers fresh GetSessions rebuild");
                    AssertTrue(!(bool)mRefresh.Invoke(null, new object[] { false, 2, 1000, 6000, false }),
                        "Clean SMTC cache within 10s reuses existing RCWs without GetSessions churn");
                    AssertTrue((bool)mRefresh.Invoke(null, new object[] { false, 2, 1000, 11000, false }),
                        "Clean SMTC cache after 10s triggers periodic reconciliation");
                    AssertTrue(!(bool)mRefresh.Invoke(null, new object[] { false, 1, int.MaxValue - 1000, unchecked(int.MaxValue + 2000), false }),
                        "ShouldRefreshSmtcSessionList handles Environment.TickCount wraparound safely");
                }

                if (mApplyPt != null)
                {
                    Type nullablePtType = mApplyPt.GetParameters()[0].ParameterType;
                    Type enumPtType = Nullable.GetUnderlyingType(nullablePtType);
                    AssertTrue(enumPtType != null && enumPtType.IsEnum, "ApplyPlaybackTypeValue accepts Nullable<MediaPlaybackType>");
                    if (enumPtType != null)
                    {
                        object[] argsNull = new object[] { null, false, true };
                        mApplyPt.Invoke(null, argsNull);
                        AssertTrue(!(bool)argsNull[1] && (bool)argsNull[2], "ApplyPlaybackTypeValue(null) preserves existing flags");

                        object ptVideo = Enum.ToObject(enumPtType, 2); // MediaPlaybackType.Video
                        object[] argsVid = new object[] { ptVideo, false, true };
                        mApplyPt.Invoke(null, argsVid);
                        AssertTrue((bool)argsVid[1] && !(bool)argsVid[2], "ApplyPlaybackTypeValue(Video) sets Video=true and Music=false");

                        object ptMusic = Enum.ToObject(enumPtType, 1); // MediaPlaybackType.Music
                        object[] argsMus = new object[] { ptMusic, true, false };
                        mApplyPt.Invoke(null, argsMus);
                        AssertTrue(!(bool)argsMus[1] && (bool)argsMus[2], "ApplyPlaybackTypeValue(Music) sets Music=true and Video=false");
                    }
                }

                if (mUnwireAll != null)
                {
                    mUnwireAll.Invoke(null, null);
                    AssertTrue(true, "UnwireAllSmtcSessions executes cleanly on empty/idle cache");
                }

                if (mPureMusic != null)
                {
                    AssertTrue((bool)mPureMusic.Invoke(null, new object[] { "ru.yandex.desktop.music.mod" }),
                        "YandexMusicMod is classified as pure music app (bypasses PlaybackType WinRT IReference)");
                    AssertTrue((bool)mPureMusic.Invoke(null, new object[] { "Spotify.exe" }),
                        "Spotify is classified as pure music app (bypasses PlaybackType WinRT IReference)");
                    AssertTrue(!(bool)mPureMusic.Invoke(null, new object[] { "opera.exe" }),
                        "Opera browser is NOT pure music app (retains single-read PlaybackType video detection)");
                }
            }

            // -----------------------------------------------------------------
            // 19. Phase 2 SmoothColor, DwmVsyncPacer Divider & TickElapsedMs (v4.1.0)
            // -----------------------------------------------------------------
            Type smoothColType = asm.GetType("DynamicIslandWin.SmoothColor");
            AssertTrue(smoothColType != null, "SmoothColor type exists");
            if (smoothColType != null)
            {
                MethodInfo mStep = smoothColType.GetMethod("Step", BindingFlags.Public | BindingFlags.Instance);
                PropertyInfo pCur = smoothColType.GetProperty("Current", BindingFlags.Public | BindingFlags.Instance);
                AssertTrue(mStep != null && pCur != null, "SmoothColor.Step and Current exist");
                if (mStep != null && pCur != null)
                {
                    int[] deltas = new int[] { 1, 2, 5, 17, 128, 255 };
                    bool allConverged = true;
                    foreach (int d in deltas)
                    {
                        var sc = Activator.CreateInstance(smoothColType, new object[] { System.Drawing.Color.FromArgb(255, 0, 0, 0) });
                        var target = System.Drawing.Color.FromArgb(255, d, Math.Min(255, d / 2), Math.Max(0, 255 - d));
                        int steps = 0;
                        while (steps < 200 && (bool)mStep.Invoke(sc, new object[] { target, 0.14f }))
                            steps++;
                        var cur = (System.Drawing.Color)pCur.GetValue(sc, null);
                        if (steps >= 200 || cur.R != target.R || cur.G != target.G || cur.B != target.B)
                            allConverged = false;
                    }
                    AssertTrue(allConverged, "SmoothColor converges to exact target RGB in < 200 steps across deltas 1..255");
                }
            }

            Type vsyncType = asm.GetType("DynamicIslandWin.DwmVsyncPacer");
            AssertTrue(vsyncType != null, "DwmVsyncPacer type exists");
            if (vsyncType != null)
            {
                MethodInfo mDiv = vsyncType.GetMethod("ComputeVblankDivider", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mDiv != null, "DwmVsyncPacer.ComputeVblankDivider exists");
                if (mDiv != null)
                {
                    AssertTrue((int)mDiv.Invoke(null, new object[] { 60.0, 60.0 }) == 1, "ComputeVblankDivider(60, 60) == 1");
                    AssertTrue((int)mDiv.Invoke(null, new object[] { 120.0, 60.0 }) == 2, "ComputeVblankDivider(120, 60) == 2");
                    AssertTrue((int)mDiv.Invoke(null, new object[] { 144.0, 60.0 }) == 2, "ComputeVblankDivider(144, 60) == 2");
                    AssertTrue((int)mDiv.Invoke(null, new object[] { 165.0, 60.0 }) == 3, "ComputeVblankDivider(165, 60) == 3");
                    AssertTrue((int)mDiv.Invoke(null, new object[] { 144.0, 144.0 }) == 1, "ComputeVblankDivider(144, 144) == 1");
                }
            }

            Type dispType = asm.GetType("DynamicIslandWin.DeferredBitmapDisposer");
            AssertTrue(dispType != null, "DeferredBitmapDisposer type exists");
            if (dispType != null)
            {
                MethodInfo mEl = dispType.GetMethod("TickElapsedMs", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mEl != null, "DeferredBitmapDisposer.TickElapsedMs exists");
                if (mEl != null)
                {
                    int beforeWrap = int.MaxValue - 250;
                    int afterWrap = unchecked(beforeWrap + 600); // crosses int.MaxValue -> int.MinValue
                    AssertTrue((int)mEl.Invoke(null, new object[] { afterWrap, beforeWrap }) == 600,
                        "TickElapsedMs computes exact positive delta across int.MaxValue -> int.MinValue wraparound");
                    AssertTrue((int)mEl.Invoke(null, new object[] { beforeWrap, beforeWrap }) == 0,
                        "TickElapsedMs returns 0 when ticks are equal");
                }
            }

            // -----------------------------------------------------------------
            // 20. Phase 4 Feature Upgrades (v4.1.0 Audit Block 4)
            // -----------------------------------------------------------------
            // 20A. ClipboardShelfManager pins + RemoveItem + ClearAll(false) + JSON persistence
            if (clipType != null)
            {
                string tmpPins = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "di_test_pins_" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    object cMgr = Activator.CreateInstance(clipType, new object[] { tmpPins });
                    MethodInfo mAdd = clipType.GetMethod("AddTextEntry", BindingFlags.Public | BindingFlags.Instance);
                    MethodInfo mSnap = clipType.GetMethod("GetSnapshot", BindingFlags.Public | BindingFlags.Instance);
                    MethodInfo mPin = clipType.GetMethod("TogglePin", BindingFlags.Public | BindingFlags.Instance);
                    MethodInfo mRem = clipType.GetMethod("RemoveItem", BindingFlags.Public | BindingFlags.Instance);
                    MethodInfo mClr = clipType.GetMethod("ClearAll", BindingFlags.Public | BindingFlags.Instance);
                    MethodInfo mCnt = clipType.GetMethod("GetCount", BindingFlags.Public | BindingFlags.Instance);
                    AssertTrue(mPin != null && mRem != null && mSnap != null, "ClipboardShelfManager exposes TogglePin/RemoveItem/GetSnapshot");
                    if (mAdd != null && mSnap != null && mPin != null && mRem != null && mClr != null && mCnt != null)
                    {
                        mAdd.Invoke(cMgr, new object[] { "Temp item A" });
                        mAdd.Invoke(cMgr, new object[] { "Pinned secret token" });
                        mAdd.Invoke(cMgr, new object[] { "Temp item B" });
                        var items = (System.Collections.IList)mSnap.Invoke(cMgr, null);
                        string pinId = null;
                        string remId = null;
                        foreach (object it in items)
                        {
                            string txt = (string)it.GetType().GetField("Text").GetValue(it);
                            string id = (string)it.GetType().GetField("Id").GetValue(it);
                            if (txt == "Pinned secret token") pinId = id;
                            if (txt == "Temp item A") remId = id;
                        }
                        AssertTrue(!string.IsNullOrEmpty(pinId) && !string.IsNullOrEmpty(remId), "ClipboardShelfManager items have non-empty Ids");
                        AssertTrue((bool)mPin.Invoke(cMgr, new object[] { pinId }), "TogglePin pins snippet");
                        AssertTrue((bool)mRem.Invoke(cMgr, new object[] { remId }), "RemoveItem removes targeted item");
                        mClr.Invoke(cMgr, new object[] { false });
                        AssertEq(1, (int)mCnt.Invoke(cMgr, null), "ClearAll(false) preserves pinned snippets and removes unpinned");
                        MethodInfo mSavePins = clipType.GetMethod("SavePinnedSnippetsSync", BindingFlags.Public | BindingFlags.Instance);
                        if (mSavePins != null) mSavePins.Invoke(cMgr, null);
                        // Reload from temp pins JSON
                        object cMgr2 = Activator.CreateInstance(clipType, new object[] { tmpPins });
                        AssertEq(1, (int)mCnt.Invoke(cMgr2, null), "Pinned clipboard snippets reload cleanly from clipboard_pins.json");
                    }
                }
                finally { try { if (System.IO.File.Exists(tmpPins)) System.IO.File.Delete(tmpPins); } catch { } }
            }

            // 20B. QuickCalcEngine (ans variable, 5-item history, compound currency, freshness badge)
            if (calcType != null)
            {
                MethodInfo mEval = calcType.GetMethod("TryEvaluate", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mSetAns = calcType.GetMethod("SetLastAnswerForTest", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mRecHist = calcType.GetMethod("RecordHistory", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mGetHist = calcType.GetMethod("GetHistorySnapshot", BindingFlags.Public | BindingFlags.Static);
                MethodInfo mFxBadge = calcType.GetMethod("FormatFxFreshnessBadge", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mSetAns != null && mRecHist != null && mGetHist != null && mFxBadge != null,
                    "QuickCalcEngine exposes SetLastAnswerForTest/RecordHistory/GetHistorySnapshot/FormatFxFreshnessBadge");
                if (mEval != null && mSetAns != null && mRecHist != null && mGetHist != null && mFxBadge != null)
                {
                    mSetAns.Invoke(null, new object[] { 25.0 });
                    object[] ansArgs = new object[] { "ans * 4 + 10", null, null };
                    AssertTrue((bool)mEval.Invoke(null, ansArgs) && (string)ansArgs[1] == "110",
                        "QuickCalc substitutes ans=25 into 'ans * 4 + 10' -> 110", (string)ansArgs[1]);

                    object[] cmp1 = new object[] { "50 usd + 20 eur", null, null };
                    AssertTrue((bool)mEval.Invoke(null, cmp1) && ((string)cmp1[1]).Contains("RUB"),
                        "QuickCalc evaluates compound currency '50 usd + 20 eur' to RUB", (string)cmp1[1]);

                    object[] cmp2 = new object[] { "3 * 15 usd", null, null };
                    AssertTrue((bool)mEval.Invoke(null, cmp2) && ((string)cmp2[1]).Contains("RUB"),
                        "QuickCalc evaluates scaled currency '3 * 15 usd' to RUB", (string)cmp2[1]);

                    for (int h = 1; h <= 7; h++)
                        mRecHist.Invoke(null, new object[] { h + " + 1", (h + 1).ToString() });
                    var hSnap = (System.Collections.Generic.List<string>)mGetHist.Invoke(null, null);
                    AssertEq(5, hSnap.Count, "QuickCalcEngine caps history snapshot at 5 items");
                    AssertEq("7 + 1", hSnap[0], "QuickCalcEngine history stores most recent expression at index 0");

                    string badge = (string)mFxBadge.Invoke(null, null);
                    AssertTrue(!string.IsNullOrEmpty(badge), "FormatFxFreshnessBadge returns non-empty status badge", badge);
                }
            }

            // 20C. ShutdownTimerService (ActionMode, FormatShortLabel, 30s no-dl hint)
            if (shutType != null)
            {
                object s4 = Activator.CreateInstance(shutType);
                PropertyInfo pMode = shutType.GetProperty("ActionMode", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo mSchedDl = shutType.GetMethod("ScheduleAfterDownloads", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo mTickDeb = shutType.GetMethod("TickOneSecondDebounced", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo mLbl = shutType.GetMethod("FormatShortLabel", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo mHint = shutType.GetMethod("ConsumeNoDownloadHintIfDue", BindingFlags.Public | BindingFlags.Instance);
                AssertTrue(pMode != null && mLbl != null && mHint != null,
                    "ShutdownTimerService exposes ActionMode/FormatShortLabel/ConsumeNoDownloadHintIfDue");
                if (pMode != null && mSchedDl != null && mTickDeb != null && mLbl != null && mHint != null)
                {
                    pMode.SetValue(s4, "Сон", null);
                    AssertEq("Сон", (string)pMode.GetValue(s4, null), "ShutdownTimerService ActionMode accepts Сон");
                    pMode.SetValue(s4, "Гибернация", null);
                    AssertEq("Гибернация", (string)pMode.GetValue(s4, null), "ShutdownTimerService ActionMode accepts Гибернация");

                    mSchedDl.Invoke(s4, null);
                    string lblWait = (string)mLbl.Invoke(s4, new object[] { 0.0f });
                    AssertTrue(lblWait.Contains("Ждёт начала"), "FormatShortLabel shows waiting before download starts", lblWait);

                    bool hintTriggered = false;
                    for (int sec = 0; sec < 31; sec++)
                    {
                        mTickDeb.Invoke(s4, new object[] { false, 3 });
                        if ((bool)mHint.Invoke(s4, null)) hintTriggered = true;
                    }
                    AssertTrue(hintTriggered, "ConsumeNoDownloadHintIfDue fires once after 30s with no active download");
                    AssertFalse((bool)mHint.Invoke(s4, null), "ConsumeNoDownloadHintIfDue is one-shot (false on repeat call)");

                    mTickDeb.Invoke(s4, new object[] { true, 3 });
                    string lblAct = (string)mLbl.Invoke(s4, new object[] { 5.0f });
                    AssertTrue(lblAct.Contains("Активна") && lblAct.Contains("5.0"), "FormatShortLabel shows active download speed", lblAct);
                }
            }

            // 20D. SmartDownloadsWatcher torrent/download-manager temp extensions
            if (dlType != null)
            {
                MethodInfo mTemp = dlType.GetMethod("IsTempDownloadFile", BindingFlags.Public | BindingFlags.Static);
                if (mTemp != null)
                {
                    AssertTrue((bool)mTemp.Invoke(null, new object[] { "game.iso.!qb" }), ".!qb (qBittorrent) recognized as temp download");
                    AssertTrue((bool)mTemp.Invoke(null, new object[] { "movie.mkv.bc!" }), ".bc! (BitComet) recognized as temp download");
                    AssertTrue((bool)mTemp.Invoke(null, new object[] { "model.bin.aria2" }), ".aria2 recognized as temp download");
                }
            }

            // 20E. SystemEventsMonitor.EvaluateLowBatteryAlert (one-shot <=15%, re-arms >=25%)
            if (sysEvType != null)
            {
                MethodInfo mLow = sysEvType.GetMethod("EvaluateLowBatteryAlert", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mLow != null, "SystemEventsMonitor.EvaluateLowBatteryAlert exists");
                if (mLow != null)
                {
                    var alerted = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    string r1 = (string)mLow.Invoke(null, new object[] { "AirPods Pro", 15, alerted });
                    AssertTrue(!string.IsNullOrEmpty(r1) && r1.Contains("15%"), "EvaluateLowBatteryAlert fires at 15%", r1);
                    string r2 = (string)mLow.Invoke(null, new object[] { "AirPods Pro", 14, alerted });
                    AssertTrue(string.IsNullOrEmpty(r2), "EvaluateLowBatteryAlert suppresses duplicate at 14%");
                    string r3 = (string)mLow.Invoke(null, new object[] { "AirPods Pro", 25, alerted });
                    AssertTrue(string.IsNullOrEmpty(r3), "EvaluateLowBatteryAlert clears alert state at >=25%");
                    string r4 = (string)mLow.Invoke(null, new object[] { "AirPods Pro", 12, alerted });
                    AssertTrue(!string.IsNullOrEmpty(r4) && r4.Contains("12%"), "EvaluateLowBatteryAlert fires again after re-charging >=25%", r4);
                }
            }

            // 20F. GameOverlayProfileManager.IsKnownGameExe expanded catalog
            if (gpType != null)
            {
                MethodInfo mKnown = gpType.GetMethod("IsKnownGameExe", BindingFlags.Public | BindingFlags.Static);
                AssertTrue(mKnown != null, "GameOverlayProfileManager.IsKnownGameExe exists");
                if (mKnown != null)
                {
                    AssertTrue((bool)mKnown.Invoke(null, new object[] { "aces.exe" }), "War Thunder (aces.exe) recognized as known game");
                    AssertTrue((bool)mKnown.Invoke(null, new object[] { "genshinimpact.exe" }), "Genshin Impact recognized as known game");
                    AssertTrue((bool)mKnown.Invoke(null, new object[] { "javaw.exe" }), "Minecraft (javaw.exe) recognized as known game");
                    AssertTrue((bool)mKnown.Invoke(null, new object[] { "worldoftanks.exe" }), "World of Tanks recognized as known game");
                    AssertFalse((bool)mKnown.Invoke(null, new object[] { "notepad.exe" }), "notepad.exe is NOT recognized as known game");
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
