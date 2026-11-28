using System;
using System.IO;
using System.Diagnostics;
using System.IO.Compression;
using System.Threading.Tasks;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.Reflection;

namespace DesktopServerSetup
{
    public partial class MainForm : Form
    {
        private string? logFilePath;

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
            btnBrowse.Click += (s, e) => {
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
                string fullResourceName = $"DesktopServerSetup.Resources.{resourceName}";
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
                string fullResourceName = $"DesktopServerSetup.Resources.{resourceName}";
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


                // Setup Components from Embedded Resources
                await SetupComponentFromResource(rootPath, "Apache 2.4", "apache24_tmp.zip", "apache24", 10, 30);
                await SetupComponentFromResource(rootPath, "PHP 8.4", "php84.zip", PhpFolder, 30, 50);
                await SetupComponentFromResource(rootPath, "MySQL 8.4 LTS", "mysql80_tmp.zip", "mysql80", 50, 80);
                await SetupComponentFromResource(rootPath, "phpMyAdmin", "pma_tmp.zip", "phpmyadmin", 80, 90);

                UpdateStatus("Finalizing folders...", 95);
                FinalizeFolders(rootPath, wwwPath);

                UpdateStatus("Configuring stack...", 98);
                ConfigureStack(rootPath, wwwPath);

                // Copy Manager from Resource
                Log("Deploying DesktopServerManager...");
                string managerDest = Path.Combine(rootPath, "DesktopServerManager.exe");
                ExtractResourceToFile("DesktopServerManager.exe", managerDest);
                Log("DesktopServerManager deployed successfully.");

                // Register PHP to Path
                string phpPath = Path.Combine(rootPath, PhpFolder);
                RegisterPhpToPath(phpPath);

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
                string managerExe = Path.Combine(rootPath, "DesktopServerManager.exe");
                
                // 1. Start Menu
                CreateShortcut(managerExe, "Monrak Manager Lite!", "Launch Monrak Desktop Server Lite!", Environment.GetFolderPath(Environment.SpecialFolder.Programs));
                
                // 2. Desktop
                CreateShortcut(managerExe, "Monrak Manager Lite!", "Launch Monrak Desktop Server Lite!", Environment.GetFolderPath(Environment.SpecialFolder.Desktop));

                UpdateStatus("Completed successfully!", 100);
                Log("SUCCESS: Monrak Desktop Server Lite! is ready.");

                // Apply initial security with empty password by default (User preference: Password = NO)
                await ApplyDatabaseSecurity(rootPath, "");

                // Apache 2.4 (VS18) and PHP 8.4 need the Microsoft Visual C++ 2015-2026 runtime
                // (14.50 or newer). Silent; Windows skips it when the same or a newer one is there.
                UpdateStatus("Installing Visual C++ runtime...", 99);
                if (!InstallVcRuntime("vc_redist.x64.exe", "Visual C++ 2015-2026"))
                {
                    MessageBox.Show("The Microsoft Visual C++ 2015-2026 runtime could not be installed.\n\nApache and PHP will not start without it. Install it from Microsoft (search \"Visual C++ Redistributable\") and start the services again.",
                        "Visual C++ runtime", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }

                string successMsg = $"Installation Complete!\n\nLocation: {rootPath}\nYour Projects: {wwwPath}\nphpMyAdmin: {wwwPath}\\phpmyadmin\n\nYou can now run DesktopServerManager.exe to manage services.";
                
                // Auto-start logic
                Log("Attempting to launch DesktopServerManager...");
                if (File.Exists(managerDest))
                {
                    try {
                        var startInfo = new ProcessStartInfo(managerDest) { 
                            UseShellExecute = true,
                            WorkingDirectory = rootPath
                        };
                        Process.Start(startInfo);
                        Log("DesktopServerManager launched successfully.");
                        
                        // Close Setup immediately after launch
                        await Task.Delay(500); // Slight delay to ensure log is written
                        Application.Exit();
                        return;
                    } catch (Exception ex) {
                        Log($"CRITICAL: Failed to launch Manager: {ex.Message}");
                        MessageBox.Show(successMsg + "\n\n(Note: DesktopServerManager failed to start automatically, please run it manually.)", "Installed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
            if (Directory.Exists(targetPath) && Directory.GetFileSystemEntries(targetPath).Any())
            {
                Log($"{name} already exists. Skipping.");
                return;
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
        string fullResourceName = $"DesktopServerSetup.Resources.{resourceName}";
        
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
                if (Directory.Exists(source)) {
                    Log("Moving Apache (subfolder)...");
                    MoveFolderIfExists(source, apacheDest, true);
                } else {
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
            string? keptData = null;
            if (Directory.Exists(mysqlTmp))
            {
                keptData = SetAside(Path.Combine(mysqlDest, "data"), Path.Combine(root, "mysql80_data_kept"));
                var dirs = Directory.GetDirectories(mysqlTmp);
                if (dirs.Length > 0) {
                    Log("Moving MySQL (subfolder)...");
                    MoveFolderIfExists(dirs.First(), mysqlDest, true);
                } else {
                    Log("Moving MySQL (root)...");
                    MoveFolderIfPossible(mysqlTmp, mysqlDest);
                }
                DeleteDirectoryIgnoreError(mysqlTmp);
                PutBack(keptData, Path.Combine(mysqlDest, "data"));
            }

            string oldPmaConfig = Path.Combine(www, "phpmyadmin", "config.inc.php");
            if (File.Exists(oldPmaConfig)) keptPmaConfig = File.ReadAllText(oldPmaConfig);

            // PHP
            string phpTmp = Path.Combine(root, PhpFolder + "_tmp");
            string phpDest = Path.Combine(root, PhpFolder);
            if (Directory.Exists(phpTmp))
            {
                Log("Moving PHP...");
                MoveFolderIfExists(phpTmp, phpDest, false);
                DeleteDirectoryIgnoreError(phpTmp);

                // Up to 2.1.0 Lite ran PHP 7.4 from php74; nothing points there any more.
                string oldPhp = Path.Combine(root, OldPhpFolder);
                if (Directory.Exists(oldPhp) && File.Exists(Path.Combine(phpDest, "php.exe")))
                {
                    Log("Removing the previous PHP 7.4 folder (php74)...");
                    DeleteDirectoryIgnoreError(oldPhp);
                }
            }

            // phpMyAdmin
            string pmaTmp = Path.Combine(root, "phpmyadmin_tmp");
            string pmaDest = Path.Combine(www, "phpmyadmin");
            if (Directory.Exists(pmaTmp))
            {
                var dirs = Directory.GetDirectories(pmaTmp);
                if (dirs.Length > 0) {
                    Log("Moving phpMyAdmin (subfolder)...");
                    MoveFolderIfExists(dirs.First(), pmaDest, true);
                } else {
                    Log("Moving phpMyAdmin (root)...");
                    MoveFolderIfPossible(pmaTmp, pmaDest);
                }
                DeleteDirectoryIgnoreError(pmaTmp);
            }
        }

        // phpMyAdmin settings found before the folders were replaced, so a user who gave root a
        // password (and wrote it there) is not locked out of the databases that were kept.
        private string? keptPmaConfig;

        // Lite's one PHP: 8.4 from 2.2.0 (PHP 7.4 reached end of life in November 2022). The
        // Manager opens php84\php.ini too. OldPhpFolder is only cleaned up on upgrade.
        private const string PhpFolder = "php84";
        private const string OldPhpFolder = "php74";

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
            string phpPath = Path.Combine(root, PhpFolder);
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

                // Rewrite the PHP paths when they are already present instead of
                // skipping. The old check only looked for php7_module, so reinstalling
                // into a different folder left httpd.conf pointing at the previous
                // location and Apache loaded PHP from a folder that no longer existed.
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
                        @"^\s*LoadModule\s+php\d?_module\s+"".*""", $"LoadModule php_module \"{phpPathUrl}/php8apache2_4.dll\"",
                        System.Text.RegularExpressions.RegexOptions.Multiline);
                }
                if (!hasIniDir && !hasPhpModule)
                {
                    content += $"\n# PHP 8.4 Integration\nPHPIniDir \"{phpPathUrl}\"\nLoadModule php_module \"{phpPathUrl}/php8apache2_4.dll\"\n";
                }
                if (!content.Contains("AddType application/x-httpd-php"))
                {
                    content += "\nAddType application/x-httpd-php .php\n";
                }
                
                File.WriteAllText(httpdConf, content);
            }

            string phpIni = Path.Combine(phpPath, "php.ini");
            if (!File.Exists(phpIni))
            {
                string phpIniDev = Path.Combine(phpPath, "php.ini-development");
                if (File.Exists(phpIniDev)) File.Copy(phpIniDev, phpIni);
            }

            // Patch on every run, not only on first install. This whole block used to sit
            // under "if php.ini is missing", so reinstalling over an existing folder kept
            // whatever was already there, including paths left by the previous location.
            if (File.Exists(phpIni))
            {
                InstallCaBundle(phpPath);
                File.WriteAllText(phpIni, PhpIniPatcher.Apply(File.ReadAllText(phpIni), phpPath));
            }

            File.WriteAllText(Path.Combine(root, @"mysql80\my.ini"), $"[mysqld]\nbasedir=\"{Path.Combine(root, "mysql80").Replace("\\", "/")}\"\ndatadir=\"{Path.Combine(root, @"mysql80\data").Replace("\\", "/")}\"\nport=3306\n");

            // --- NEW: phpMyAdmin Configuration ---
            Log("Configuring phpMyAdmin...");
            string pmaPath = Path.Combine(www, "phpmyadmin");
            string pmaConfig = Path.Combine(pmaPath, "config.inc.php");
            if (Directory.Exists(pmaPath))
            {
                string pmaConfigContent = "<?php\n" +
                    "$cfg['blowfish_secret'] = 'desktopserver_secret_key_32_chars_long';\n" +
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
                if (keptPmaConfig != null)
                {
                    File.WriteAllText(pmaConfig, keptPmaConfig);
                    Log("phpMyAdmin: kept the existing config.inc.php.");
                }
                else
                {
                    File.WriteAllText(pmaConfig, pmaConfigContent);
                    Log("phpMyAdmin config.inc.php created with AllowNoPassword=true.");
                }
            }
        }

        private void RegisterUninstaller(string installLocation, string uninstallerPath)
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\DesktopServerLite"))
                {
                    key.SetValue("DisplayName", "Monrak Desktop Server Lite");
                    key.SetValue("DisplayVersion", "2.2.0");
                    key.SetValue("Publisher", "Monrak Net");
                    key.SetValue("UninstallString", $"\"{uninstallerPath}\" /uninstall");
                    key.SetValue("DisplayIcon", uninstallerPath);
                    key.SetValue("InstallLocation", installLocation);
                    key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                    key.SetValue("EstimatedSize", 450 * 1024); // Approx 450MB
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

                // Update phpMyAdmin config
                string pmaConfig = Path.Combine(root, "www", "phpmyadmin", "config.inc.php");
                if (File.Exists(pmaConfig))
                {
                    Log("Updating phpMyAdmin credentials...");
                    string content = File.ReadAllText(pmaConfig);
                    content = content.Replace("password'] = '';", $"password'] = '{password}';");
                    content = content.Replace("AllowNoPassword'] = true;", "AllowNoPassword'] = true;"); // Always true
                    File.WriteAllText(pmaConfig, content);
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
                
                if (MessageBox.Show($"Are you sure you want to uninstall Monrak Desktop Server Lite?\n\nThis stops its services and deletes the whole folder {root}, including your projects in www and your MySQL databases.\n\nCopy anything you want to keep out of that folder first.", "Uninstall", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                {
                    return;
                }

                // 1. Kill Processes
                KillRunningProcesses(root);
                System.Threading.Thread.Sleep(2000);

                // 2. Remove Registry
            try
            {
                Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\DesktopServerLite", false);
            }
            catch { }

            // 2b. Remove the "Start with Windows" entry, including the names older
            // builds wrote. Without this the value survives uninstall and Windows
            // keeps trying to launch a deleted exe at every boot.
            try
            {
                using (var runKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    runKey?.DeleteValue("MonrakManagerLite", false);
                    runKey?.DeleteValue("DesktopServerManager", false);
                    runKey?.DeleteValue("MonrakDesktopServerLite", false);
                }
            }
            catch { }

            // 3. Remove Shortcuts
            try
            {
                // Start Menu
                string startMenuPath = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                string lnkPath = Path.Combine(startMenuPath, "Monrak Net", "Monrak Manager Lite!.lnk");
                if (File.Exists(lnkPath)) File.Delete(lnkPath);
                
                // Desktop
                string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                string desktopLnk = Path.Combine(desktopPath, "Monrak Manager Lite!.lnk");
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

        private void RegisterPhpToPath(string phpPath)
        {
            try
            {
                Log("Registering PHP to User Environment Path...");
                const string pathKey = "Path";
                var scope = EnvironmentVariableTarget.User;
                string currentPath = Environment.GetEnvironmentVariable(pathKey, scope) ?? "";

                // An install from before 2.2.0 put its php74 folder on the Path; that folder is gone now,
                // and left first on the Path it would still shadow the new PHP 8.4 in a terminal.
                string oldPhp = Path.Combine(Path.GetDirectoryName(phpPath) ?? "", OldPhpFolder);
                var entries = currentPath.Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();
                int removed = entries.RemoveAll(p => p.Trim().TrimEnd('\\').Equals(oldPhp, StringComparison.OrdinalIgnoreCase));
                if (removed > 0)
                {
                    currentPath = string.Join(";", entries);
                    Environment.SetEnvironmentVariable(pathKey, currentPath, scope);
                    Log($"Removed the old PHP 7.4 entry from Path: {oldPhp}");
                }

                if (!currentPath.Split(';').Any(p => p.Trim().Equals(phpPath, StringComparison.OrdinalIgnoreCase)))
                {
                    string newPath = currentPath.TrimEnd(';') + ";" + phpPath;
                    Environment.SetEnvironmentVariable(pathKey, newPath, scope);
                    Log("PHP successfully added to Path.");
                }
                else
                {
                    Log("PHP already exists in Path.");
                }
            }
            catch (Exception ex)
            {
                Log($"Failed to register PHP to Path: {ex.Message}");
            }
        }
    }
}
