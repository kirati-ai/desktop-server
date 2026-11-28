using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;

namespace DesktopServerSetupPro
{
    public partial class MainForm : Form
    {
        private string? logFilePath;

        // Every PHP Pro bundles: the label, the zip in Resources (php.exe at its root) and the folder.
        // The Manager lists the same folders (DesktopServerManagerPro MainForm, AllPhpVersions).
        private static readonly (string Name, string Zip, string Folder)[] PhpVersions =
        {
            ("PHP 7.4", "php74.zip", "php74"),
            ("PHP 5.6", "php56.zip", "php56"),
            ("PHP 8.2", "php82.zip", "php82"),
            ("PHP 8.3", "php83.zip", "php83"),
            ("PHP 8.4", "php84.zip", "php84"),
            ("PHP 8.5", "php85.zip", "php85"),
            ("PHP 8.6", "php86.zip", "php86"),
        };

        // phpMyAdmin settings found before the folders were replaced, so a user who gave root a
        // password (and wrote it there) is not locked out of the databases that were kept.
        private readonly Dictionary<string, string> keptPmaConfigs = new();

        public MainForm(string[] args)
        {
            InitializeComponent();

            if (args.Contains("/uninstall"))
            {
                RunUninstall();
                Environment.Exit(0);
                return;
            }

            WireEvents();
            LoadResources();
        }

        public MainForm() : this(Array.Empty<string>()) {}

        private void WireEvents()
        {
            btnBrowse.Click += (s, e) =>
            {
                using (var fbd = new FolderBrowserDialog())
                {
                    if (fbd.ShowDialog() == DialogResult.OK)
                    {
                        txtInstallPath.Text = fbd.SelectedPath;
                    }
                }
            };
            btnStart.Click += async (s, e) => await StartInstallation();
        }

        private void LoadResources()
        {
            this.Icon = LoadIconFromResource("app_icon.ico");
        }

        private Image? LoadImageFromResource(string resourceName)
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                string fullResourceName = $"DesktopServerSetupPro.Resources.{resourceName}";
                using (Stream? stream = assembly.GetManifestResourceStream(fullResourceName))
                {
                    if (stream != null) return Image.FromStream(stream);
                }
                Log($"Warning: Image resource '{fullResourceName}' not found.");
            }
            catch (Exception ex)
            {
                Log($"Failed to load image {resourceName}: {ex.Message}");
            }
            return null;
        }

        private Icon? LoadIconFromResource(string resourceName)
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                string fullResourceName = $"DesktopServerSetupPro.Resources.{resourceName}";
                using (Stream? stream = assembly.GetManifestResourceStream(fullResourceName))
                {
                    if (stream != null) return new Icon(stream);
                }
                Log($"Warning: Icon resource '{fullResourceName}' not found.");
            }
            catch (Exception ex)
            {
                Log($"Failed to load icon {resourceName}: {ex.Message}");
            }
            return null;
        }

        private void Log(string msg)
        {
            if (txtLog.InvokeRequired)
            {
                txtLog.Invoke(new Action(() => Log(msg)));
                return;
            }
            string logLine = $"[{DateTime.Now:HH:mm:ss}] {msg}";
            txtLog.AppendText(logLine + "\r\n");
            txtLog.SelectionStart = txtLog.Text.Length;
            txtLog.ScrollToCaret();

            // Write to install.log file
            if (!string.IsNullOrEmpty(logFilePath))
            {
                try
                {
                    File.AppendAllText(logFilePath, logLine + Environment.NewLine);
                }
                catch { /* Ignore logging errors */ }
            }
        }

        private void UpdateStatus(string status, int progress)
        {
            if (lblStatus.InvokeRequired)
            {
                lblStatus.Invoke(new Action(() => UpdateStatus(status, progress)));
                return;
            }
            lblStatus.Text = status;
            progressBar.Value = Math.Min(100, Math.Max(0, progress));
        }

        private async Task StartInstallation()
        {
            string baseRoot = txtInstallPath.Text.Trim();
            string? pathProblem = InstallPath.Reject(baseRoot);
            if (pathProblem != null)
            {
                MessageBox.Show(pathProblem, "Choose a different folder",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string rootPath = baseRoot;
            string wwwPath = Path.Combine(rootPath, "www");
            logFilePath = Path.Combine(rootPath, "install.log");

            btnStart.Enabled = false;
            btnBrowse.Enabled = false;
            txtInstallPath.ReadOnly = true;

            try
            {
                if (!Directory.Exists(rootPath)) Directory.CreateDirectory(rootPath);

                // Initialize log file
                File.WriteAllText(logFilePath, $"--- Installation Started at {DateTime.Now} ---" + Environment.NewLine);
                Log($"Installation started at {rootPath}");

                // Installing over an existing copy: its Apache and MySQL hold files open, and the
                // folders they live in are about to be replaced. Only this installation's own
                // processes are stopped; another stack or another copy elsewhere is left alone.
                KillRunningProcesses(rootPath);
                await Task.Delay(1500);

                UpdateStatus("Preparing directories...", 5);
                if (!Directory.Exists(wwwPath)) Directory.CreateDirectory(wwwPath);

                // Setup Initial Landing Page
                Log("Creating initial landing page...");
                string indexDest = Path.Combine(wwwPath, "index.html");
                if (!File.Exists(indexDest))
                {
                    ExtractResourceToFile("index.html", indexDest);
                }

                // Setup Logo
                string logoDest = Path.Combine(wwwPath, "app_logo.png");
                if (!File.Exists(logoDest))
                {
                    ExtractResourceToFile("app_logo.png", logoDest);
                }

                // Setup Favicon
                string faviconDest = Path.Combine(wwwPath, "favicon.ico");
                if (!File.Exists(faviconDest))
                {
                    Log("Deploying favicon...");
                    ExtractResourceToFile("app_icon.ico", faviconDest);
                }


                // Setup Components from Embedded Resources
                await SetupComponentFromResource(rootPath, "Apache 2.4", "apache24_tmp.zip", "apache24", 10, 25);
                int phpStep = 35 / PhpVersions.Length;
                for (int i = 0; i < PhpVersions.Length; i++)
                {
                    var php = PhpVersions[i];
                    await SetupComponentFromResource(rootPath, php.Name, php.Zip, php.Folder, 25 + i * phpStep, 25 + (i + 1) * phpStep);
                }
                await SetupComponentFromResource(rootPath, "MySQL 8.4 LTS", "mysql80_tmp.zip", "mysql80", 60, 75);
                await SetupComponentFromResource(rootPath, "phpMyAdmin (Main)", "pma_tmp.zip", "phpmyadmin", 70, 80);
                await SetupComponentFromResource(rootPath, "phpMyAdmin (5.6)", "pma56_tmp.zip", "phpmyadmin56", 80, 90);

                UpdateStatus("Finalizing folders...", 95);
                FinalizeFolders(rootPath, wwwPath);

                UpdateStatus("Configuring stack...", 98);
                ConfigureStack(rootPath, wwwPath);

                // Copy Manager from Resource
                Log("Deploying DesktopServerManagerPro...");
                string managerDest = Path.Combine(rootPath, "DesktopServerManagerPro.exe");
                ExtractResourceToFile("DesktopServerManagerPro.exe", managerDest);
                Log("DesktopServerManagerPro deployed successfully.");

                // Removed RegisterPhpToPath call as we now use isolated environments in Manager
                // string phpPath = Path.Combine(rootPath, "php74");
                // RegisterPhpToPath(phpPath);

                // NEW: Clean up ANY existing PHP paths from User Path to avoid conflicts
                CleanPhpFromPath();

                UpdateStatus("Completed successfully!", 100);
                UpdateStatus("Completed successfully!", 100);
                Log("SUCCESS: DesktopServer Pro is ready.");

                UpdateStatus("Registering Uninstaller...", 98);
                string uninstallerPath = Path.Combine(rootPath, "Uninstaller.exe");
                try
                {
                    File.Copy(Application.ExecutablePath, uninstallerPath, true);
                    RegisterUninstaller(rootPath, uninstallerPath);
                    Log("Uninstaller registered successfully.");
                }
                catch (Exception ex)
                {
                    Log($"Warning: Failed to create uninstaller: {ex.Message}");
                }

                // Create Shortcuts
                UpdateStatus("Creating Shortcuts...", 99);
                string managerExe = Path.Combine(rootPath, "DesktopServerManagerPro.exe");
                
                // 1. Start Menu
                CreateShortcut(managerExe, "Monrak Manager Pro!", "Launch Monrak Desktop Server Pro!", Environment.GetFolderPath(Environment.SpecialFolder.Programs));
                
                // 2. Desktop
                CreateShortcut(managerExe, "Monrak Manager Pro!", "Launch Monrak Desktop Server Pro!", Environment.GetFolderPath(Environment.SpecialFolder.Desktop));

                UpdateStatus("Completed successfully!", 100);
                Log("SUCCESS: Monrak Desktop Server Pro! is ready.");

                // Apply initial security with empty password by default (User preference: Password = NO)
                await ApplyDatabaseSecurity(rootPath, "");

                // --- Microsoft Visual C++ runtimes ---
                // Apache 2.4 (VS18) and PHP 7.4-8.6 need the 2015-2026 runtime (14.50 or newer);
                // PHP 5.6 needs the separate 2012 one. Both install silently and are skipped by
                // Windows when the same or a newer one is already there.
                UpdateStatus("Installing Visual C++ runtimes...", 99);
                var vcProblems = new List<string>();
                if (!InstallVcRuntime("vc_redist.x64.exe", "Visual C++ 2015-2026")) vcProblems.Add("Visual C++ 2015-2026 (Apache, PHP 7.4-8.6)");
                if (!InstallVcRuntime("vcredist_x64.exe", "Visual C++ 2012")) vcProblems.Add("Visual C++ 2012 (PHP 5.6)");
                if (vcProblems.Count > 0)
                {
                    MessageBox.Show("These Microsoft runtimes could not be installed:\n\n- " + string.Join("\n- ", vcProblems) +
                        "\n\nApache or PHP will not start without them. Install them from Microsoft (search \"Visual C++ Redistributable\") and start the services again.",
                        "Visual C++ runtime", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                // -------------------------------------

                string successMsg = $"Installation Complete!\n\nLocation: {rootPath}\nYour Projects: {wwwPath}\nphpMyAdmin: {wwwPath}\\phpmyadmin\n\nYou can now run DesktopServerManagerPro.exe to manage services.";
                
                // Auto-start logic
                Log("Attempting to launch DesktopServerManagerPro...");
                if (File.Exists(managerDest))
                {
                    try {
                        var startInfo = new ProcessStartInfo(managerDest) { 
                            UseShellExecute = true,
                            WorkingDirectory = rootPath
                        };
                        Process.Start(startInfo);
                        Log("DesktopServerManagerPro launched successfully.");
                        
                        // Close Setup immediately after launch
                        await Task.Delay(500); // Slight delay to ensure log is written
                        Application.Exit();
                        return;
                    } catch (Exception ex) {
                        Log($"CRITICAL: Failed to launch Manager: {ex.Message}");
                        MessageBox.Show(successMsg + "\n\n(Note: DesktopServerManagerPro failed to start automatically, please run it manually.)", "Installed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
                else
                {
                    Log("CRITICAL: Manager EXE not found at " + managerDest);
                    MessageBox.Show("Installation seemed to succeed, but the Manager executable was not found. Please check your antivirus or installation path.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch (Exception ex)
            {
                Log($"ERROR: {ex.Message}");
                Log($"Stack Trace: {ex.StackTrace}");
                UpdateStatus("Installation failed.", progressBar.Value);
                MessageBox.Show($"Installation failed: {ex.Message}\n\nCheck install.log for details.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                btnStart.Enabled = true;
                btnBrowse.Enabled = true;
                txtInstallPath.ReadOnly = false;
            }
        }

        private async Task SetupComponentFromResource(string root, string name, string resourceFileName, string targetFolder, int startProg, int endProg)
        {
            UpdateStatus($"Setting up {name}...", startProg);
            string targetPath = Path.Combine(root, targetFolder);
            // We want to overwrite to ensure fresh files, so we don't skip anymore
            if (Directory.Exists(targetPath))
            {
                Log($"{name} exists. Preparing for fresh install...");
            }

            Log($"Extracting {name} from bundle...");
            string tempZip = Path.Combine(Path.GetTempPath(), resourceFileName);

            try
            {
                ExtractResourceToFile(resourceFileName, tempZip);

                UpdateStatus($"Extracting {name} files...", (startProg + endProg) / 2);
                string tmpDir = Path.Combine(root, targetFolder + "_tmp");
                if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
                Directory.CreateDirectory(tmpDir);

                await Task.Run(() => ZipFile.ExtractToDirectory(tempZip, tmpDir));
                Log($"{name} extraction completed.");
            }
            finally
            {
                if (File.Exists(tempZip)) File.Delete(tempZip);
            }
        }

        private void ExtractResourceToFile(string resourceName, string destPath)
    {
        var assembly = Assembly.GetExecutingAssembly();
        // Try logical name first
        string fullResourceName = $"DesktopServerSetupPro.Resources.{resourceName}";
        
        using (Stream? stream = assembly.GetManifestResourceStream(fullResourceName))
        {
            if (stream == null) 
            {
                // Fallback: Try finding it by suffix
                var allResources = assembly.GetManifestResourceNames();
                var match = allResources.FirstOrDefault(r => r.EndsWith(resourceName));
                
                if (match != null)
                {
                    Log($"Resource '{resourceName}' found as '{match}'.");
                    using (Stream? s2 = assembly.GetManifestResourceStream(match))
                    {
                        using (FileStream fs = new FileStream(destPath, FileMode.Create))
                        {
                            s2?.CopyTo(fs);
                        }
                    }
                    return;
                }

                Log($"Error: Resource '{resourceName}' not found. Available: {string.Join(", ", allResources)}");
                throw new Exception($"Resource '{resourceName}' not found in bundle.");
            }

            using (FileStream fs = new FileStream(destPath, FileMode.Create))
            {
                stream.CopyTo(fs);
            }
        }
    }

    // Puts the CA list next to PHP's own openssl.cnf; PhpIniPatcher points curl.cainfo at it
    // when it is there. A build made without cacert.pem still installs, just without it.
    private void InstallCaBundle(string phpDir)
    {
        try
        {
            string sslDir = Path.Combine(phpDir, "extras", "ssl");
            Directory.CreateDirectory(sslDir);
            ExtractResourceToFile("cacert.pem", Path.Combine(sslDir, "cacert.pem"));
        }
        catch (Exception ex)
        {
            Log($"Warning: CA bundle not installed, cURL will reject https:// ({ex.Message})");
        }
    }

    private void CreateShortcut(string targetPath, string shortcutName, string description, string parentFolder)
    {
        try
        {
            string appFolder = parentFolder;
            if (parentFolder == Environment.GetFolderPath(Environment.SpecialFolder.Programs))
            {
                appFolder = Path.Combine(parentFolder, "Monrak Net");
                if (!Directory.Exists(appFolder)) Directory.CreateDirectory(appFolder);
            }

            Log($"Creating shortcut: {shortcutName} in {appFolder}...");
            string shortcutLocation = Path.Combine(appFolder, shortcutName + ".lnk");
            
            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType != null)
            {
                dynamic shell = Activator.CreateInstance(shellType)!;
                dynamic shortcut = shell.CreateShortcut(shortcutLocation);
                
                shortcut.TargetPath = targetPath;
                shortcut.WorkingDirectory = Path.GetDirectoryName(targetPath);
                shortcut.Description = description;
                shortcut.IconLocation = targetPath;
                shortcut.Save();
                Log($"Shortcut created successfully at {shortcutLocation}");
            }
        }
        catch (Exception ex)
        {
            Log($"Failed to create shortcut: {ex.Message}");
        }
    }

        private void FinalizeFolders(string root, string www)
        {
            Log("Finalizing directory structures...");

            // Apache
            string apacheTmp = Path.Combine(root, "apache24_tmp");
            string apacheDest = Path.Combine(root, "apache24");
            if (Directory.Exists(apacheTmp))
            {
                string source = Path.Combine(apacheTmp, "Apache24");
                if (Directory.Exists(source))
                {
                    Log("Moving Apache (subfolder)...");
                    MoveFolderIfExists(source, apacheDest, true);
                }
                else
                {
                    Log("Moving Apache (root)...");
                    MoveFolderIfPossible(apacheTmp, apacheDest);
                }
                DeleteDirectoryIgnoreError(apacheTmp);
            }

            // MySQL. The program files are replaced, the databases are not: an existing data
            // folder is set aside before the old folder goes and put back into the new one.
            // MySQL 8.4 upgrades an 8.0 data folder by itself on its first start.
            string mysqlTmp = Path.Combine(root, "mysql80_tmp");
            string mysqlDest = Path.Combine(root, "mysql80");
            if (Directory.Exists(mysqlTmp))
            {
                string? keptData = SetAside(Path.Combine(mysqlDest, "data"), Path.Combine(root, "mysql80_data_kept"));
                var dirs = Directory.GetDirectories(mysqlTmp);
                if (dirs.Length > 0)
                {
                    Log("Moving MySQL (subfolder)...");
                    MoveFolderIfExists(dirs.First(), mysqlDest, true);
                }
                else
                {
                    Log("Moving MySQL (root)...");
                    MoveFolderIfPossible(mysqlTmp, mysqlDest);
                }
                DeleteDirectoryIgnoreError(mysqlTmp);
                PutBack(keptData, Path.Combine(mysqlDest, "data"));
            }

            // Every bundled PHP: the zip holds php.exe at its root, so the _tmp folder is the PHP folder
            foreach (var php in PhpVersions)
            {
                string phpTmp = Path.Combine(root, php.Folder + "_tmp");
                if (Directory.Exists(phpTmp))
                {
                    Log($"Moving {php.Name}...");
                    MoveFolderIfExists(phpTmp, Path.Combine(root, php.Folder), false);
                    DeleteDirectoryIgnoreError(phpTmp);
                }
            }

            foreach (var pma in new[] { "phpmyadmin", "phpmyadmin56" })
            {
                string oldConfig = Path.Combine(www, pma, "config.inc.php");
                if (File.Exists(oldConfig)) keptPmaConfigs[pma] = File.ReadAllText(oldConfig);
            }

            // phpMyAdmin
            string pmaTmp = Path.Combine(root, "phpmyadmin_tmp");
            string pmaDest = Path.Combine(www, "phpmyadmin");
            if (Directory.Exists(pmaTmp))
            {
                var dirs = Directory.GetDirectories(pmaTmp);
                if (dirs.Length > 0)
                {
                    Log("Moving phpMyAdmin (subfolder)...");
                    MoveFolderIfExists(dirs.First(), pmaDest, true);
                }
                else
                {
                    Log("Moving phpMyAdmin (root)...");
                    MoveFolderIfPossible(pmaTmp, pmaDest);
                }
                DeleteDirectoryIgnoreError(pmaTmp);
            }

            // phpMyAdmin 5.6
            string pma56Tmp = Path.Combine(root, "phpmyadmin56_tmp");
            string pma56Dest = Path.Combine(www, "phpmyadmin56");
            if (Directory.Exists(pma56Tmp))
            {
                var dirs = Directory.GetDirectories(pma56Tmp);
                if (dirs.Length > 0)
                {
                    Log("Moving phpMyAdmin 5.6 (subfolder)...");
                    MoveFolderIfExists(dirs.First(), pma56Dest, true);
                }
                else
                {
                    Log("Moving phpMyAdmin 5.6 (root)...");
                    MoveFolderIfPossible(pma56Tmp, pma56Dest);
                }
                DeleteDirectoryIgnoreError(pma56Tmp);
            }

            // CRITICAL: Copy PHP Core DLLs to Apache Bin for legacy compatibility (PHP 5.x)
            // This ensures extensions like curl, openssl, and mysqli always find their dependencies.
            try
            {
                string apacheBin = Path.Combine(root, @"apache24\bin");
                if (Directory.Exists(apacheBin))
                {
                    var php56Path = Path.Combine(root, "php56");
                    if (Directory.Exists(php56Path))
                    {
                        Log("Copying PHP 5.6 Core DLLs to Apache bin...");
                        string[] legacyDlls = { "libeay32.dll", "ssleay32.dll", "libmysql.dll", "php5ts.dll" };
                        foreach (var dll in legacyDlls)
                        {
                            string src = Path.Combine(php56Path, dll);
                            if (File.Exists(src)) File.Copy(src, Path.Combine(apacheBin, dll), true);
                        }
                    }
                }
            }
            catch (Exception ex) { Log($"DLL Copy Warning: {ex.Message}"); }
        }

        // Runs one bundled Microsoft redistributable silently. Exit codes that mean "fine": 0, 1638
        // (this or a newer version is already installed), 3010 and 1641 (done, restart pending).
        private bool InstallVcRuntime(string resourceName, string label)
        {
            try
            {
                string exe = Path.Combine(Path.GetTempPath(), resourceName);
                ExtractResourceToFile(resourceName, exe);
                Log($"Installing {label} ({resourceName} /install /quiet /norestart)...");
                using var proc = Process.Start(new ProcessStartInfo(exe, "/install /quiet /norestart") { UseShellExecute = true });
                if (proc == null) return false;
                proc.WaitForExit();
                int code = proc.ExitCode;
                try { File.Delete(exe); } catch { }
                bool ok = code is 0 or 1638 or 3010 or 1641;
                Log($"{label}: exit code {code}{(ok ? "" : " (failed)")}");
                return ok;
            }
            catch (Exception ex)
            {
                // Includes the user declining the Windows permission prompt.
                Log($"{label} not installed: {ex.Message}");
                return false;
            }
        }

        // Moves an existing folder out of harm's way; returns where it went, or null if there was none.
        private string? SetAside(string folder, string keepAt)
        {
            if (!Directory.Exists(folder)) return null;
            if (Directory.Exists(keepAt))
            {
                // Left by an install that stopped halfway: that copy is the user's data, never overwrite it.
                Log($"Kept data from an earlier attempt is still at {keepAt}; leaving {folder} where it is.");
                throw new IOException($"Your databases from an earlier install attempt are in {keepAt}. Move them back to {folder} (or out of the way) and run Setup again.");
            }
            Log($"Keeping existing databases: {folder} -> {keepAt}");
            Directory.Move(folder, keepAt);
            return keepAt;
        }

        private void PutBack(string? kept, string folder)
        {
            if (kept == null) return;
            if (Directory.Exists(folder))
            {
                // A bundle never ships a data folder, but never mix two: keep the user's, park the other.
                string stray = folder + "_bundled_" + DateTime.Now.ToString("yyyyMMddHHmmss");
                Directory.Move(folder, stray);
                Log($"Bundled data folder moved aside to {stray}");
            }
            Directory.Move(kept, folder);
            Log($"Existing databases restored to {folder}");
        }

        private void MoveFolderIfPossible(string source, string dest)
        {
            if (!Directory.Exists(source)) return;
            if (Directory.Exists(dest)) try { Directory.Delete(dest, true); } catch { }
            try { Directory.Move(source, dest); } catch (Exception ex) { Log($"Move failed: {ex.Message}"); }
        }

        private void DeleteDirectoryIgnoreError(string path)
        {
            if (!Directory.Exists(path)) return;
            try { Directory.Delete(path, true); } catch { }
        }

        private void MoveFolderIfExists(string source, string dest, bool deleteTmp)
        {
            if (!Directory.Exists(source)) return;
            try
            {
                if (Directory.Exists(dest))
                {
                    Log($"Removing existing folder: {dest}");
                    Directory.Delete(dest, true);
                }

                Log($"Moving: {source} -> {dest}");
                Directory.Move(source, dest);
            }
            catch (Exception ex)
            {
                Log($"Critical Move Failure: {ex.Message}");
                throw; // Rethrow to show error box
            }
        }

        private void ConfigureStack(string root, string www)
        {
            Log("Configuring Apache and PHP...");
            string httpdConf = Path.Combine(root, @"apache24\conf\httpd.conf");
            string phpPath = Path.Combine(root, "php74");
            if (File.Exists(httpdConf) && Directory.Exists(phpPath))
            {
                string content = File.ReadAllText(httpdConf);
                string rootUrl = root.Replace("\\", "/");
                string wwwUrl = www.Replace("\\", "/");
                string phpPathUrl = phpPath.Replace("\\", "/");

                // Robust Replacement using Regex
                // 1. Define SRVROOT
                content = System.Text.RegularExpressions.Regex.Replace(content,
                    @"^Define\s+SRVROOT\s+"".*""",
                    $"Define SRVROOT \"{rootUrl}/apache24\"",
                    System.Text.RegularExpressions.RegexOptions.Multiline);

                // 2. ServerRoot (sometimes used instead of SRVROOT)
                content = System.Text.RegularExpressions.Regex.Replace(content,
                    @"^ServerRoot\s+"".*""",
                    $"ServerRoot \"{rootUrl}/apache24\"",
                    System.Text.RegularExpressions.RegexOptions.Multiline);

                // 3. DocumentRoot
                content = System.Text.RegularExpressions.Regex.Replace(content,
                    @"^DocumentRoot\s+"".*""",
                    $"DocumentRoot \"{wwwUrl}\"",
                    System.Text.RegularExpressions.RegexOptions.Multiline);

                // 4. Directory index for DocumentRoot
                // We find the tag that looks like <Directory "..."> and replace its path
                // Note: This is a bit tricky, so we target the standard ${SRVROOT}/htdocs or any path
                content = System.Text.RegularExpressions.Regex.Replace(content,
                    @"<Directory\s+"".*?"">",
                    (m) => m.Value.Contains("cgi-bin") ? m.Value : $"<Directory \"{wwwUrl}\">",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                // --- NEW: Auto-Config Enhancements ---
                // 1. Enable .htaccess (AllowOverride All for the document root)
                // Note: We do this after Replacing the Directory tag so we are reasonably sure we are in the right context
                content = content.Replace("AllowOverride None", "AllowOverride All");

                // 2. Enable mod_rewrite
                content = content.Replace("#LoadModule rewrite_module modules/mod_rewrite.so", "LoadModule rewrite_module modules/mod_rewrite.so");

                // 3. Set PHP as priority index
                content = content.Replace("DirectoryIndex index.html", "DirectoryIndex index.php index.html index.htm");

                // 4. Security Headers
                if (!content.Contains("ServerTokens Prod"))
                {
                    content += "\n# Security Headers\nServerTokens Prod\nServerSignature Off\n";
                }
                // -------------------------------------

                // PHP Integration. An existing block is repointed at this install rather than
                // left alone: the old one may name a path that no longer exists, and appending
                // a second block (what happened whenever the user had switched to PHP 8.x,
                // where the module is named php_module) leaves Apache loading two at once.
                // Setup owns the baseline, so this resets the stack to the bundled PHP 7.4.
                bool hasIniDir = System.Text.RegularExpressions.Regex.IsMatch(content,
                    @"^\s*PHPIniDir\s+"".*""", System.Text.RegularExpressions.RegexOptions.Multiline);
                bool hasPhpModule = System.Text.RegularExpressions.Regex.IsMatch(content,
                    @"^\s*LoadModule\s+php\d?_module\s+"".*""", System.Text.RegularExpressions.RegexOptions.Multiline);

                if (hasIniDir)
                {
                    content = System.Text.RegularExpressions.Regex.Replace(content,
                        @"^\s*PHPIniDir\s+"".*""", $"PHPIniDir \"{phpPathUrl}\"",
                        System.Text.RegularExpressions.RegexOptions.Multiline);
                }
                if (hasPhpModule)
                {
                    content = System.Text.RegularExpressions.Regex.Replace(content,
                        @"^\s*LoadModule\s+php\d?_module\s+"".*""", $"LoadModule php7_module \"{phpPathUrl}/php7apache2_4.dll\"",
                        System.Text.RegularExpressions.RegexOptions.Multiline);
                }
                if (!hasIniDir && !hasPhpModule)
                {
                    content += $"\n# PHP 7.4 Integration\nPHPIniDir \"{phpPathUrl}\"\nLoadModule php7_module \"{phpPathUrl}/php7apache2_4.dll\"\n";
                }
                if (!content.Contains("AddType application/x-httpd-php"))
                {
                    content += "\nAddType application/x-httpd-php .php\n";
                }

                File.WriteAllText(httpdConf, content);
            }


            // Loop through ALL PHP folders to apply optimization (php56, php82, etc.)
            var phpDirs = Directory.GetDirectories(root, "php*");
            foreach (var pDir in phpDirs)
            {
                string iniPath = Path.Combine(pDir, "php.ini");
                // If php.ini doesn't exist, try copying from development template
                if (!File.Exists(iniPath))
                {
                    string devIni = Path.Combine(pDir, "php.ini-development");
                    if (File.Exists(devIni)) File.Copy(devIni, iniPath);
                }

                if (File.Exists(iniPath))
                {
                    // Pro installs four PHP versions side by side and they do not carry the
                    // same extensions, or even spell them the same way; the patcher works
                    // from what each folder and its stock php.ini really contain.
                    InstallCaBundle(pDir);
                    File.WriteAllText(iniPath, PhpIniPatcher.Apply(File.ReadAllText(iniPath), pDir));
                    Log($"Configured php.ini for {Path.GetFileName(pDir)} (Robust Mode)");
                }
            }

            File.WriteAllText(Path.Combine(root, @"mysql80\my.ini"),
                $"[mysqld]\n" +
                $"basedir=\"{Path.Combine(root, "mysql80").Replace("\\", "/")}\"\n" +
                $"datadir=\"{Path.Combine(root, @"mysql80\data").Replace("\\", "/")}\"\n" +
                $"port=3306\n" +
                $"# PHP 5.6's mysqli and phpMyAdmin 4.9 only speak mysql_native_password. MySQL 8.4\n" +
                $"# no longer knows default_authentication_plugin (the server refuses to start with it)\n" +
                $"# and ships the plugin switched off: turn it on and make it the default for new users.\n" +
                $"mysql_native_password=ON\n" +
                $"authentication_policy=mysql_native_password\n" +
                $"character-set-server=utf8\n" +
                $"collation-server=utf8_general_ci\n" +
                $"skip-character-set-client-handshake\n");

            // --- NEW: phpMyAdmin Configuration ---
            Log("Configuring phpMyAdmin...");
            string pmaPath = Path.Combine(www, "phpmyadmin");
            string pmaConfig = Path.Combine(pmaPath, "config.inc.php");
            if (Directory.Exists(pmaPath))
            {
                string pmaConfigContent = "<?php\n" +
                    "$cfg['blowfish_secret'] = 'monraknet_secret_key_32_chars_long';\n" +
                    "$i = 0;\n" +
                    "$i++;\n" +
                    "$cfg['Servers'][$i]['auth_type'] = 'config';\n" +
                    "$cfg['Servers'][$i]['host'] = '127.0.0.1';\n" +
                    "$cfg['Servers'][$i]['user'] = 'root';\n" +
                    "$cfg['Servers'][$i]['password'] = '';\n" +
                    "$cfg['Servers'][$i]['compress'] = false;\n" +
                    "$cfg['Servers'][$i]['AllowNoPassword'] = true;\n" +
                    "$cfg['Servers'][$i]['DisableIS'] = true;\n" +
                    "$cfg['UploadDir'] = '';\n" +
                    "$cfg['SaveDir'] = '';\n" +
                    "?>";
                if (keptPmaConfigs.TryGetValue("phpmyadmin", out var keptMain))
                {
                    File.WriteAllText(pmaConfig, keptMain);
                    Log("phpMyAdmin: kept the existing config.inc.php.");
                }
                else
                {
                    File.WriteAllText(pmaConfig, pmaConfigContent);
                    Log("phpMyAdmin config.inc.php created with AllowNoPassword=true.");
                }
            }

            // Config for pma56
            string pma56Path = Path.Combine(www, "phpmyadmin56");
            string pma56Config = Path.Combine(pma56Path, "config.inc.php");
            if (Directory.Exists(pma56Path))
            {
                // Re-use same content
                string pmaConfigContent = "<?php\n" +
                   "$cfg['blowfish_secret'] = 'monraknet_secret_key_32_chars_long';\n" +
                   "$i = 0;\n" +
                   "$i++;\n" +
                   "$cfg['Servers'][$i]['auth_type'] = 'config';\n" +
                   "$cfg['Servers'][$i]['host'] = '127.0.0.1';\n" +
                   "$cfg['Servers'][$i]['user'] = 'root';\n" +
                   "$cfg['Servers'][$i]['password'] = '';\n" +
                   "$cfg['Servers'][$i]['compress'] = false;\n" +
                   "$cfg['Servers'][$i]['AllowNoPassword'] = true;\n" +
                   "$cfg['Servers'][$i]['DisableIS'] = true;\n" +
                   "$cfg['UploadDir'] = '';\n" +
                   "$cfg['SaveDir'] = '';\n" +
                   "?>";
                if (keptPmaConfigs.TryGetValue("phpmyadmin56", out var kept56))
                {
                    File.WriteAllText(pma56Config, kept56);
                    Log("phpMyAdmin 5.6: kept the existing config.inc.php.");
                }
                else
                {
                    File.WriteAllText(pma56Config, pmaConfigContent);
                    Log("phpMyAdmin 5.6 config.inc.php created.");
                }
            }
        }

        // Removed RegisterPhpToPath method entirely to keep system clean.

        private void RegisterUninstaller(string installLocation, string uninstallerPath)
        {
            try
            {
                // Registry Key: StackServerPro
                using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\DesktopServerPro"))
                {
                    key.SetValue("DisplayName", "Monrak Desktop Server Pro");
                    key.SetValue("DisplayVersion", "2.2.0");
                    key.SetValue("Publisher", "Monrak Net");
                    key.SetValue("UninstallString", $"\"{uninstallerPath}\" /uninstall");
                    key.SetValue("DisplayIcon", uninstallerPath);
                    key.SetValue("InstallLocation", installLocation);
                    key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                    key.SetValue("EstimatedSize", 1200 * 1024); // Approx 1.2GB
                    key.SetValue("URLInfoAbout", "https://monrak.net");
                    key.SetValue("HelpLink", "https://monrak.net/support");
                    key.SetValue("NoModify", 1);
                    key.SetValue("NoRepair", 1);
                }
            }
            catch (Exception ex)
            {
                Log($"Failed to register uninstaller: {ex.Message}");
            }
        }

        private async Task ApplyDatabaseSecurity(string root, string password)
        {
            await Task.Yield();
            try
            {
                Log("Applying initial database security...");
                UpdateStatus("Configuring Security...", 99);

                // MySQL itself needs nothing here: the Manager creates the data folder on its first
                // start with --initialize-insecure, which leaves root without a password, and a data
                // folder kept from an earlier install keeps whatever root password it already had.
                // (An earlier "mysqld --bootstrap" step lived here; MySQL 8 has no such option.)

                // Update phpMyAdmin config (Pro has two PMAs: Core and Legacy)
                string[] pmaConfigs = {
                    Path.Combine(root, "www", "phpmyadmin", "config.inc.php"),
                    Path.Combine(root, "www", "phpmyadmin56", "config.inc.php")
                };

                foreach (var pmaConfig in pmaConfigs)
                {
                    if (File.Exists(pmaConfig))
                    {
                        Log($"Updating {Path.GetFileName(Path.GetDirectoryName(pmaConfig))} credentials...");
                        string content = File.ReadAllText(pmaConfig);
                        content = content.Replace("password'] = '';", $"password'] = '{password}';");
                        content = content.Replace("AllowNoPassword'] = true;", "AllowNoPassword'] = true;"); // Always true
                        File.WriteAllText(pmaConfig, content);
                    }
                }
                
                Log("Database security applied successfully.");
            }
            catch (Exception ex)
            {
                Log($"Warning: Could not apply database security automatically: {ex.Message}");
            }
        }

        // Stops the stack's processes that run from this installation's folder. A process of the
        // same name from somewhere else (another stack, another copy, the user's own MySQL) is not
        // ours and is left running; so is one whose path cannot be read.
        private void KillRunningProcesses(string root)
        {
            string[] procs = {
                "DesktopServerManagerGo", "DesktopServerManager", "DesktopServerManagerPro",
                "rr", "mariadbd", "mysqld", "postgres", "pg_ctl", "php-cgi", "pgAdmin4",
                "mysql", "mariadb", "psql", "httpd"
            };
            string prefix = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            foreach (var pName in procs)
            {
                foreach (var p in Process.GetProcessesByName(pName))
                {
                    try
                    {
                        string? path = p.MainModule?.FileName;
                        if (path == null || !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                        Log($"Stopping {pName} ({path})...");
                        p.Kill();
                        p.WaitForExit(5000);
                    }
                    catch { }
                }
            }
        }

        private void RunUninstall()
        {
            try
            {
                string self = Application.ExecutablePath;
                string root = Path.GetDirectoryName(self) ?? "";
                
                if (MessageBox.Show($"Are you sure you want to uninstall DesktopServer Pro?\n\nThis stops its services and deletes the whole folder {root}, including your projects in www and your MySQL databases.\n\nCopy anything you want to keep out of that folder first.", "Uninstall", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                {
                    return;
                }

            // 1. Kill Processes
            KillRunningProcesses(root);
            System.Threading.Thread.Sleep(2000);

            // 2. Remove Registry
            try
            {
                Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\DesktopServerPro", false);
            }
            catch {}

            // 2b. Remove the "Start with Windows" entry, including the name older
            // builds shared with the Lite edition. Without this the value survives
            // uninstall and Windows keeps launching a deleted exe at every boot.
            try
            {
                using (var runKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    runKey?.DeleteValue("MonrakManagerPro", false);
                    runKey?.DeleteValue("DesktopServerManager", false);
                }
            }
            catch {}

            // 3. Remove Shortcuts
            try
            {
                // Start Menu
                string startMenuPath = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                string lnkPath = Path.Combine(startMenuPath, "Monrak Net", "Monrak Manager Pro!.lnk");
                if (File.Exists(lnkPath)) File.Delete(lnkPath);
                
                // Desktop
                string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                string desktopLnk = Path.Combine(desktopPath, "Monrak Manager Pro!.lnk");
                if (File.Exists(desktopLnk)) File.Delete(desktopLnk);

                // Cleanup empty directory in Start Menu
                string appStartMenuPath = Path.Combine(startMenuPath, "Monrak Net");
                if (Directory.Exists(appStartMenuPath) && !Directory.EnumerateFileSystemEntries(appStartMenuPath).Any())
                {
                    Directory.Delete(appStartMenuPath, false);
                }
            }
            catch { }

                // 4. Self-Cleanup Script
                if (!string.IsNullOrEmpty(root) && Directory.Exists(root))
                {
                    // Create a temporary cleanup script
                    string tempDir = Path.GetTempPath();
                    string batchFile = Path.Combine(tempDir, "desktopserver_cleanup.bat");
                    
                    File.WriteAllText(batchFile, $@"
@echo off
timeout /t 3 /nobreak >nul
:retry
rmdir /s /q ""{root}""
if exist ""{root}"" (
    timeout /t 2 /nobreak >nul
    goto retry
)
del ""%~f0""
");
                    
                    Process.Start(new ProcessStartInfo(batchFile) 
                    { 
                        CreateNoWindow = true, 
                        UseShellExecute = true, 
                        WindowStyle = ProcessWindowStyle.Hidden 
                    });
                }
                
                MessageBox.Show("Uninstallation complete.", "Success", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Uninstall Error: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void CleanPhpFromPath()
        {
            try
            {
                Log("Checking and cleaning PHP from Windows Path...");
                const string pathKey = "Path";
                var scope = EnvironmentVariableTarget.User;
                string currentPath = Environment.GetEnvironmentVariable(pathKey, scope) ?? "";

                var paths = currentPath.Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();
                int removedCount = 0;

                // Remove any path containing "php" (case-insensitive) that looks like a PHP folder
                for (int i = paths.Count - 1; i >= 0; i--)
                {
                    string p = paths[i];
                    if (p.ToLower().Contains("php") && (p.ToLower().Contains("bin") || File.Exists(Path.Combine(p, "php.exe"))))
                    {
                        Log($"Removing conflicting Path: {p}");
                        paths.RemoveAt(i);
                        removedCount++;
                    }
                }

                if (removedCount > 0)
                {
                    string newPath = string.Join(";", paths);
                    Environment.SetEnvironmentVariable(pathKey, newPath, scope);
                    Log($"Cleanup complete. Removed {removedCount} PHP path(s).");
                }
                else
                {
                    Log("No conflicting PHP paths found.");
                }
            }
            catch (Exception ex)
            {
                Log($"Warning: Failed to clean Path: {ex.Message}");
            }
        }
    }
}
