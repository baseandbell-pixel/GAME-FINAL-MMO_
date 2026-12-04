using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Unity Editor Tool สำหรับ Build Windows Release (.exe) และดันแพตช์ขึ้น itch.io อัตโนมัติผ่าน Butler CLI
/// เปิดใช้งานได้ที่เมนู: Tools -> GAME-FINAL-MMO -> Itch.io Build & Patch Publisher
/// </summary>
public class ItchPublishWindow : EditorWindow
{
    private const string ButlerDownloadUrl = "https://broth.itch.zone/butler/windows-amd64/LATEST/archive/default";

    private string PrefPrefix => $"GMMO_Itch_{Application.dataPath.GetHashCode()}_";

    private string _itchUser = "";
    private string _projectSlug = "together-we-strong";
    private string _channel = "win-64";
    private string _buildFolder = "Builds/Win64_Release";
    private string _exeName = "TogetherWeStrong.exe";
    private string _version = "1.0.0";
    private bool _autoBumpPatchOnPublish = true;
    private bool _alsoCreateZipBackup = false;

    private string _butlerPath = "";
    private string _butlerVersionText = "";
    private bool _isBusy;
    private string _statusLine = "Ready";
    private readonly StringBuilder _logBuilder = new StringBuilder(2048);
    private Vector2 _logScroll;

    [MenuItem("Tools/GAME-FINAL-MMO/Itch.io Build & Patch Publisher", priority = 200)]
    public static void ShowWindow()
    {
        var win = GetWindow<ItchPublishWindow>("itch.io Publisher");
        win.minSize = new Vector2(540f, 600f);
        win.Show();
    }

    private void OnEnable()
    {
        _itchUser = EditorPrefs.GetString(PrefPrefix + "User", "");
        _projectSlug = EditorPrefs.GetString(PrefPrefix + "Slug", "together-we-strong");
        _channel = EditorPrefs.GetString(PrefPrefix + "Channel", "win-64");
        _buildFolder = EditorPrefs.GetString(PrefPrefix + "BuildFolder", "Builds/Win64_Release");
        _exeName = EditorPrefs.GetString(PrefPrefix + "ExeName", "TogetherWeStrong.exe");
        _autoBumpPatchOnPublish = EditorPrefs.GetBool(PrefPrefix + "AutoBump", true);
        _alsoCreateZipBackup = EditorPrefs.GetBool(PrefPrefix + "ZipBackup", false);
        _version = string.IsNullOrWhiteSpace(PlayerSettings.bundleVersion) ? "1.0.0" : PlayerSettings.bundleVersion;

        RefreshButlerPath();
    }

    private void SavePrefs()
    {
        EditorPrefs.SetString(PrefPrefix + "User", _itchUser.Trim());
        EditorPrefs.SetString(PrefPrefix + "Slug", _projectSlug.Trim());
        EditorPrefs.SetString(PrefPrefix + "Channel", _channel.Trim());
        EditorPrefs.SetString(PrefPrefix + "BuildFolder", _buildFolder.Trim());
        EditorPrefs.SetString(PrefPrefix + "ExeName", _exeName.Trim());
        EditorPrefs.SetBool(PrefPrefix + "AutoBump", _autoBumpPatchOnPublish);
        EditorPrefs.SetBool(PrefPrefix + "ZipBackup", _alsoCreateZipBackup);
    }

    private void OnGUI()
    {
        EditorGUILayout.Space(8);
        GUILayout.Label("GAME-FINAL-MMO — itch.io Build & Auto-Patch Publisher", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Build เวอร์ชัน Release (ตัดระบบ GM ออกอัตโนมัติ) และดันแพตช์ขึ้น itch.io ผ่าน Butler CLI\n" +
            "ผู้เล่นที่เปิดผ่านแอป itch Desktop จะได้อัปเดตเฉพาะไฟล์ที่เปลี่ยน (Delta Patch) อัตโนมัติ",
            MessageType.Info);

        EditorGUILayout.Space(6);
        DrawButlerSection();

        EditorGUILayout.Space(8);
        DrawItchTargetSection();

        EditorGUILayout.Space(8);
        DrawBuildSection();

        EditorGUILayout.Space(10);
        DrawActionButtons();

        EditorGUILayout.Space(8);
        DrawLogSection();
    }

    private void DrawButlerSection()
    {
        EditorGUILayout.BeginVertical("box");
        GUILayout.Label("1. Butler CLI (เครื่องมืออัปโหลดทางการของ itch.io)", EditorStyles.boldLabel);

        bool hasButler = !string.IsNullOrEmpty(_butlerPath) && File.Exists(_butlerPath);
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("Status:", hasButler
            ? $"Installed ({_butlerVersionText})"
            : "Not Installed (กดปุ่ม Install เพื่อติดตั้งอัตโนมัติได้เลย)");
        GUI.enabled = !_isBusy;
        if (GUILayout.Button("Refresh", GUILayout.Width(72)))
            RefreshButlerPath();
        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();

        if (hasButler)
        {
            EditorGUILayout.LabelField("Path:", _butlerPath, EditorStyles.miniLabel);
        }

        EditorGUILayout.BeginHorizontal();
        GUI.enabled = !_isBusy;
        if (!hasButler)
        {
            if (GUILayout.Button("Install Butler Automatically", GUILayout.Height(28)))
                _ = InstallButlerAsync();
        }
        else
        {
            if (GUILayout.Button("Login itch.io (Browser OAuth)", GUILayout.Height(26)))
                RunButlerLogin();
            if (GUILayout.Button("Verify Login / Help", GUILayout.Height(26)))
                _ = RunButlerCommandAsync("-V", "Checking Butler version");
        }
        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();
    }

    private void DrawItchTargetSection()
    {
        EditorGUILayout.BeginVertical("box");
        GUILayout.Label("2. itch.io Target (เป้าหมายที่จะดันแพตช์ขึ้น)", EditorStyles.boldLabel);

        EditorGUI.BeginChangeCheck();
        _itchUser = EditorGUILayout.TextField("itch.io Username", _itchUser);
        _projectSlug = EditorGUILayout.TextField("Project URL Slug", _projectSlug);
        _channel = EditorGUILayout.TextField("Channel", _channel);

        string targetPreview = string.IsNullOrWhiteSpace(_itchUser) || string.IsNullOrWhiteSpace(_projectSlug)
            ? "(กรอก Username และ Project Slug จาก URL หน้าเกมบน itch.io เช่น myname/together-we-strong)"
            : $"Target: {_itchUser.Trim()}/{_projectSlug.Trim()}:{_channel.Trim()}";
        EditorGUILayout.LabelField(targetPreview, EditorStyles.miniLabel);

        EditorGUILayout.Space(4);
        EditorGUILayout.BeginHorizontal();
        _version = EditorGUILayout.TextField("Game Version", _version);
        if (GUILayout.Button("+Patch", GUILayout.Width(64)))
        {
            _version = BumpPatchVersion(_version);
            ApplyVersionToPlayerSettings(_version);
        }
        if (GUILayout.Button("+Minor", GUILayout.Width(64)))
        {
            _version = BumpMinorVersion(_version);
            ApplyVersionToPlayerSettings(_version);
        }
        EditorGUILayout.EndHorizontal();

        _autoBumpPatchOnPublish = EditorGUILayout.ToggleLeft("Auto-bump Patch version (+0.0.1) on 'Build & Push Patch'", _autoBumpPatchOnPublish);

        if (EditorGUI.EndChangeCheck())
            SavePrefs();

        EditorGUILayout.EndVertical();
    }

    private void DrawBuildSection()
    {
        EditorGUILayout.BeginVertical("box");
        GUILayout.Label("3. Windows 64-bit Release Build Settings", EditorStyles.boldLabel);

        EditorGUI.BeginChangeCheck();
        _buildFolder = EditorGUILayout.TextField("Build Folder", _buildFolder);
        _exeName = EditorGUILayout.TextField("Executable Name", _exeName);
        _alsoCreateZipBackup = EditorGUILayout.ToggleLeft("Also create .zip backup alongside build", _alsoCreateZipBackup);
        if (EditorGUI.EndChangeCheck())
            SavePrefs();

        var enabledScenes = GetEnabledBuildScenes();
        EditorGUILayout.LabelField($"Enabled Scenes ({enabledScenes.Length}): {string.Join(", ", enabledScenes)}", EditorStyles.miniLabel);
        EditorGUILayout.EndVertical();
    }

    private void DrawActionButtons()
    {
        bool hasButler = !string.IsNullOrEmpty(_butlerPath) && File.Exists(_butlerPath);
        bool hasTarget = !string.IsNullOrWhiteSpace(_itchUser) && !string.IsNullOrWhiteSpace(_projectSlug);

        GUI.enabled = !_isBusy;
        Color prevBg = GUI.backgroundColor;

        GUI.backgroundColor = new Color(0.32f, 0.78f, 0.48f, 1f);
        GUI.enabled = !_isBusy && hasButler && hasTarget;
        if (GUILayout.Button("Build Release & Push Patch to itch.io (1-Click)", GUILayout.Height(38)))
        {
            _ = BuildAndPublishAsync();
        }
        GUI.backgroundColor = prevBg;

        EditorGUILayout.Space(4);
        EditorGUILayout.BeginHorizontal();
        GUI.enabled = !_isBusy;
        if (GUILayout.Button("Build Release Only (.exe)", GUILayout.Height(28)))
        {
            BuildReleaseFolder();
        }

        GUI.enabled = !_isBusy && hasButler && hasTarget && Directory.Exists(ResolveAbsolutePath(_buildFolder));
        if (GUILayout.Button("Push Existing Build to itch.io", GUILayout.Height(28)))
        {
            _ = PushExistingBuildAsync();
        }
        EditorGUILayout.EndHorizontal();

        GUI.enabled = true;

        if (!hasButler || !hasTarget)
        {
            string msg = !hasButler
                ? "กรุณากด 'Install Butler Automatically' แล้วกด 'Login itch.io' ก่อนใช้งานปุ่ม Push"
                : "กรุณากรอก itch.io Username และ Project URL Slug (จากหน้าโปรเจกต์บน itch.io)";
            EditorGUILayout.HelpBox(msg, MessageType.Warning);
        }
    }

    private void DrawLogSection()
    {
        EditorGUILayout.BeginVertical("box");
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label($"Status: {_statusLine}", EditorStyles.boldLabel);
        if (GUILayout.Button("Clear Log", GUILayout.Width(74)))
            _logBuilder.Clear();
        EditorGUILayout.EndHorizontal();

        _logScroll = EditorGUILayout.BeginScrollView(_logScroll, GUILayout.ExpandHeight(true), GUILayout.MinHeight(140));
        EditorGUILayout.TextArea(_logBuilder.ToString(), GUILayout.ExpandHeight(true));
        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    // ------------------------------------------------------------------ Core Operations

    private async Task BuildAndPublishAsync()
    {
        SavePrefs();
        if (_autoBumpPatchOnPublish)
        {
            _version = BumpPatchVersion(_version);
        }
        ApplyVersionToPlayerSettings(_version);

        if (!BuildReleaseFolder())
        {
            _statusLine = "Build Failed";
            Repaint();
            return;
        }

        await PushExistingBuildAsync();
    }

    private bool BuildReleaseFolder()
    {
        SavePrefs();
        ApplyVersionToPlayerSettings(_version);

        string[] scenes = GetEnabledBuildScenes();
        if (scenes.Length == 0)
        {
            AppendLog("[ERROR] No enabled scenes found in EditorBuildSettings!");
            return false;
        }

        string absBuildDir = ResolveAbsolutePath(_buildFolder);
        Directory.CreateDirectory(absBuildDir);
        string exeFile = _exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? _exeName : _exeName + ".exe";
        string outputExePath = Path.Combine(absBuildDir, exeFile);

        PlayerSettings.runInBackground = true;
        AssetDatabase.SaveAssets();

        _statusLine = $"Building Release v{_version}...";
        AppendLog($"[BUILD] Starting Windows x64 Release Build v{_version} -> {outputExePath}");
        Repaint();

        var opts = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = outputExePath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None // Release Build: strips UNITY_EDITOR & DEVELOPMENT_BUILD (GM disabled!)
        };

        BuildReport report = BuildPipeline.BuildPlayer(opts);
        if (report.summary.result != BuildResult.Succeeded)
        {
            AppendLog($"[BUILD FAILED] Result={report.summary.result}, Errors={report.summary.totalErrors}");
            _statusLine = "Build Failed";
            Repaint();
            return false;
        }

        // Remove BurstDebugInformation_DoNotShip / BackUpThisFolder_ButDontShipItWithYourGame
        foreach (string sub in Directory.GetDirectories(absBuildDir))
        {
            string dirName = Path.GetFileName(sub);
            if (dirName.IndexOf("DoNotShip", StringComparison.OrdinalIgnoreCase) >= 0 ||
                dirName.IndexOf("DontShip", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Directory.Delete(sub, true);
                AppendLog($"[CLEANUP] Removed {dirName}");
            }
        }

        if (_alsoCreateZipBackup)
        {
            string parentDir = Path.GetDirectoryName(absBuildDir) ?? absBuildDir;
            string zipName = $"{Path.GetFileNameWithoutExtension(exeFile)}_Win64_v{_version}.zip";
            string zipPath = Path.Combine(parentDir, zipName);
            if (File.Exists(zipPath)) File.Delete(zipPath);
            ZipFile.CreateFromDirectory(absBuildDir, zipPath, System.IO.Compression.CompressionLevel.Optimal, false);
            AppendLog($"[ZIP] Created backup: {zipPath}");
        }

        AppendLog($"[BUILD SUCCEEDED] v{_version} ({report.summary.totalTime.TotalSeconds:F1}s)");
        _statusLine = $"Build Ready (v{_version})";
        Repaint();
        return true;
    }

    private async Task PushExistingBuildAsync()
    {
        if (string.IsNullOrEmpty(_butlerPath) || !File.Exists(_butlerPath))
        {
            AppendLog("[ERROR] Butler is not installed.");
            return;
        }

        string absBuildDir = ResolveAbsolutePath(_buildFolder);
        if (!Directory.Exists(absBuildDir))
        {
            AppendLog($"[ERROR] Build folder does not exist: {absBuildDir}");
            return;
        }

        string target = $"{_itchUser.Trim()}/{_projectSlug.Trim()}:{_channel.Trim()}";
        string args = $"push \"{absBuildDir}\" {target} --userversion \"{_version.Trim()}\"";
        int exitCode = await RunButlerCommandAsync(args, $"Pushing v{_version} to {target}");
        if (exitCode == 0)
        {
            AppendLog($"[ITCH.IO] Successfully published v{_version} to {target}!");
            _statusLine = $"Published v{_version}!";
        }
        else
        {
            AppendLog($"[ITCH.IO ERROR] Push failed (exit={exitCode}). Make sure you clicked 'Login itch.io' and created the project page first.");
            _statusLine = "Push Failed";
        }
        Repaint();
    }

    private void RunButlerLogin()
    {
        if (string.IsNullOrEmpty(_butlerPath) || !File.Exists(_butlerPath)) return;
        AppendLog("[BUTLER] Opening terminal/browser for itch.io OAuth login...");
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _butlerPath,
                Arguments = "login",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            AppendLog("[ERROR] Failed launching butler login: " + ex.Message);
        }
    }

    private async Task InstallButlerAsync()
    {
        _isBusy = true;
        _statusLine = "Downloading Butler CLI...";
        AppendLog($"[BUTLER] Downloading from {ButlerDownloadUrl} ...");
        Repaint();

        try
        {
            string installDir = ResolveAbsolutePath("UserSettings/ItchButler");
            Directory.CreateDirectory(installDir);
            string zipPath = Path.Combine(installDir, "butler.zip");

            using (var client = new HttpClient())
            {
                byte[] bytes = await client.GetByteArrayAsync(ButlerDownloadUrl);
                File.WriteAllBytes(zipPath, bytes);
            }

            string exeTarget = Path.Combine(installDir, "butler.exe");
            if (File.Exists(exeTarget)) File.Delete(exeTarget);
            ZipFile.ExtractToDirectory(zipPath, installDir, overwriteFiles: true);
            if (File.Exists(zipPath)) File.Delete(zipPath);

            RefreshButlerPath();
            AppendLog($"[BUTLER] Installed successfully at: {_butlerPath}");
            _statusLine = "Butler Installed! Click 'Login itch.io' next.";
        }
        catch (Exception ex)
        {
            AppendLog("[ERROR] Butler install failed: " + ex.Message);
            _statusLine = "Install Failed";
        }
        finally
        {
            _isBusy = false;
            Repaint();
        }
    }

    private async Task<int> RunButlerCommandAsync(string args, string statusLabel)
    {
        _isBusy = true;
        _statusLine = statusLabel;
        AppendLog($"> butler {args}");
        Repaint();

        try
        {
            return await Task.Run(() =>
            {
                var psi = new ProcessStartInfo
                {
                    FileName = _butlerPath,
                    Arguments = args,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                using var proc = new Process { StartInfo = psi };
                proc.OutputDataReceived += (_, e) => { if (!string.IsNullOrEmpty(e.Data)) AppendLog(e.Data); };
                proc.ErrorDataReceived += (_, e) => { if (!string.IsNullOrEmpty(e.Data)) AppendLog("[STDERR] " + e.Data); };
                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                proc.WaitForExit();
                return proc.ExitCode;
            });
        }
        finally
        {
            _isBusy = false;
            Repaint();
        }
    }

    // ------------------------------------------------------------------ Helpers

    private void RefreshButlerPath()
    {
        string localButler = ResolveAbsolutePath("UserSettings/ItchButler/butler.exe");
        if (File.Exists(localButler))
        {
            _butlerPath = localButler;
        }
        else
        {
            _butlerPath = FindOnPath("butler.exe") ?? "";
        }

        _butlerVersionText = "";
        if (!string.IsNullOrEmpty(_butlerPath) && File.Exists(_butlerPath))
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = _butlerPath,
                    Arguments = "-V",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using var p = Process.Start(psi);
                if (p != null)
                {
                    string outTxt = p.StandardOutput.ReadToEnd().Trim();
                    string errTxt = p.StandardError.ReadToEnd().Trim();
                    p.WaitForExit(3000);
                    _butlerVersionText = !string.IsNullOrEmpty(outTxt) ? outTxt : errTxt;
                    if (_butlerVersionText.Length > 48) _butlerVersionText = _butlerVersionText.Substring(0, 48);
                }
            }
            catch
            {
                _butlerVersionText = "Ready";
            }
        }
    }

    private static string FindOnPath(string exe)
    {
        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (string dir in pathEnv.Split(Path.PathSeparator))
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            string candidate = Path.Combine(dir.Trim(), exe);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private static string ResolveAbsolutePath(string projectRelativeOrAbs)
    {
        if (Path.IsPathRooted(projectRelativeOrAbs)) return projectRelativeOrAbs;
        string root = Path.GetDirectoryName(Application.dataPath) ?? Directory.GetCurrentDirectory();
        return Path.GetFullPath(Path.Combine(root, projectRelativeOrAbs));
    }

    private static string[] GetEnabledBuildScenes()
    {
        var list = new List<string>();
        foreach (var s in EditorBuildSettings.scenes)
        {
            if (s.enabled && !string.IsNullOrEmpty(s.path))
                list.Add(s.path);
        }
        return list.ToArray();
    }

    private static void ApplyVersionToPlayerSettings(string ver)
    {
        if (!string.IsNullOrWhiteSpace(ver) && PlayerSettings.bundleVersion != ver.Trim())
        {
            PlayerSettings.bundleVersion = ver.Trim();
            AssetDatabase.SaveAssets();
        }
    }

    private static string BumpPatchVersion(string ver)
    {
        if (Version.TryParse(ver?.Trim(), out var v))
        {
            int build = v.Build >= 0 ? v.Build + 1 : 1;
            return $"{v.Major}.{v.Minor}.{build}";
        }
        return "1.0.1";
    }

    private static string BumpMinorVersion(string ver)
    {
        if (Version.TryParse(ver?.Trim(), out var v))
            return $"{v.Major}.{v.Minor + 1}.0";
        return "1.1.0";
    }

    private void AppendLog(string line)
    {
        lock (_logBuilder)
        {
            _logBuilder.AppendLine(line);
        }
        Debug.Log("[ItchPublish] " + line);
    }
}
