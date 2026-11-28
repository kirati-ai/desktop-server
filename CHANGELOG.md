# Changelog

Every release of Monrak Desktop Server, newest first. All three editions (Lite, Pro, Go) share one version number.

## 2.2.0 — 2026-11-28

**Lite moves from PHP 7.4 to PHP 8.4.28.** PHP 7.4 reached end of life in November 2022 and has had no security
fixes since; PHP 8.4 is supported until the end of 2028. Lite now ships the official
`php-8.4.28-Win32-vs17-x64.zip` (SHA-256 `59ccaa095d0f0c3fbb9f7e2bfd86713ebac032d5783cc22bc8934e2285629999`) in a
`php84` folder, loaded by Apache as `php_module` (`php8apache2_4.dll`).

- Upgrading a Lite install replaces `php74` with `php84`: Apache's `httpd.conf` is repointed, the old folder is
  removed, and the old `php74` entry is taken off your user Path (the new one is added) so a terminal finds PHP 8.4.
  Your `www` projects and MySQL databases are kept, as in 2.1.0.
- Projects that still need PHP 7.4 (or 5.6) can use **Pro**, which keeps every version side by side.
- Pro and Go are unchanged apart from the version number.

## 2.1.0 — 2026-11-28

Every bundled component brought up to its latest release, three new PHP versions in Pro, and reinstalling
no longer throws your databases away. Every download was checked against its publisher's checksum.

| Component | 2.0.x | 2.1.0 | Editions |
| :--- | :--- | :--- | :--- |
| Apache httpd (Apache Lounge, Win64) | 2.4.66 VS17 | **2.4.71 VS18** | Lite, Pro |
| MySQL | 8.0.27 (end of life since April 2026) | **8.4.13 LTS** | Lite, Pro |
| PHP | 7.4 / 5.6, 7.4, 8.2, 8.4 / 8.4 | 7.4 / **5.6, 7.4, 8.2, 8.3, 8.4, 8.5, 8.6** / **8.5.13** | Lite / Pro / Go |
| MariaDB | 12.2.2 | **12.3.4 LTS** | Go |
| PostgreSQL + pgAdmin 4 (EDB binaries) | 17.2 | **17.12** | Go |
| RoadRunner | 2025.1.6 | **3.2.0** | Go |
| Composer | 2.9.2 | **2.11.3** | Go |
| Visual C++ runtime | 2012 only, Pro, on request | **2015-2026 (14.52)** everywhere, + 2012 in Pro | all |
| CA bundle (curl.se) | older snapshot | November 2026 snapshot | all |

New PHP in Pro: 8.3.37, 8.5.13 and 8.6.0 (official `php-8.3.37-Win32-vs16-x64.zip`, `php-8.5.13-Win32-vs17-x64.zip`,
`php-8.6.0-Win32-vs18-x64.zip`), switchable from the Manager like the others. phpMyAdmin 5.2.3 (the latest) officially
supports PHP up to 8.3; under 8.5 or 8.6 it may show deprecation notices.

**Your data survives a reinstall.** Installing over an existing copy used to delete `mysql80\data` (Lite, Pro) and
`mariadb\data` and `postgres\data` (Go) along with the program files, leaving empty databases. Setup now moves each
data folder aside, installs the new program files and puts it back, keeps your phpMyAdmin `config.inc.php`, and
leaves the root/postgres passwords and `pg_hba.conf` of kept databases alone. MySQL 8.4 upgrades an 8.0 data folder
by itself on its first start; PostgreSQL stays on 17 so existing data opens without `pg_upgrade`.

Also fixed:
- MySQL 8.4 would refuse to start: `default_authentication_plugin` no longer exists. Pro now turns
  `mysql_native_password` on and makes it the default, so PHP 5.6 and phpMyAdmin 4.9 can still log in.
- Setup only stops processes running from its own folder (it used to kill every `httpd`, `mysqld`, `php` … on the
  machine), and stops them before replacing files, so installing over a running copy no longer fails halfway.
- The Visual C++ runtimes are installed silently, with the result checked; Apache and PHP 7.4+ previously relied on
  one being there already.
- PHP 8.5+ has OPcache built in: the php.ini patcher no longer looks for `php_opcache.dll` there, so OPcache's
  development settings apply again.
- Go: MariaDB is initialised with `mariadb-install-db`; RoadRunner 3 config (middleware order, log output list);
  `spiral/roadrunner-worker ^3.8` and `spiral/roadrunner-http ^4.2`; a stale `composer.lock` and the old `php84`
  folder are removed on upgrade; the unused MySQL 8.0 zip is no longer bundled (about 200 MB smaller).
- Go no longer advertises pgvector, which was never bundled.
- Uninstall says plainly that it deletes the whole folder, including `www` and the databases.
- An old `--bootstrap` password step that MySQL 8 does not support was removed.

## 2.0.1 — 2026-11-28

Security update: the bundled PHP builds move to the latest patch releases, which close the vulnerabilities fixed
upstream since 2.0.0.

- **PHP 8.4.25 → 8.4.28** (Pro and Go), official Windows build `php-8.4.28-Win32-vs17-x64.zip`,
  SHA-256 `59ccaa095d0f0c3fbb9f7e2bfd86713ebac032d5783cc22bc8934e2285629999`.
- **PHP 8.2.30 → 8.2.36** (Pro), official Windows build `php-8.2.36-Win32-vs16-x64.zip`,
  SHA-256 `324a5d297a82e2d8f3748c8a30b61247cb70fa1fc54927f6ccb5d9272ee437f7`.
- Go: the new project's `composer.json` pins `platform.php` to 8.4.28 to match.
- PHP 7.4.33 (Lite, Pro) and 5.6.40 (Pro) are unchanged: both branches reached end of life upstream and get no
  more fixes. They stay for old projects only; do not expose them to the internet.
- One version number everywhere: the installers, the managers and the Windows "Apps" list all say 2.0.1
  (before this, the installers registered 1.0.1 and the managers 1.0.0 or 2.0.0).
- The copyright holder is named the same everywhere: Monrak Net (Kirati Kittikhun).

## 2.0.0 — 2026-09-19

- Pro: PHP 8.4 added next to 5.6, 7.4 and 8.2 (bundled: 5.6.40, 7.4.33, 8.2.30, 8.4.25). Go: PHP 8.4.25.
- php.ini: the full developer extension set and a development-mode php.ini; values are set in place, so
  re-running the installer no longer duplicates them.
- HTTPS from PHP works out of the box: a Mozilla CA bundle (`cacert.pem`) ships with every edition and
  `curl.cainfo` points at it (Composer, API calls and package installs no longer fail with SSL errno 60).
- The installer refuses an install folder that PHP or the uninstaller cannot handle.
- Manager: a service is judged by this installation's own processes, not by any process of the same name.
- Go: the composer platform pin matches the bundled PHP; the pieces the Go build needs are carried in the project.
- Single-file installers are compressed; binary dependencies are kept out of the repository (see `BUILD_GUIDE.md`).
- Licence settled as MIT.

## 1.0 — 2026-02

- First public release: Lite (Apache, MySQL, PHP 7.4, phpMyAdmin), Pro (multi-PHP 5.6 / 7.4 / 8.2) and
  Go (RoadRunner, PHP 8.4, MariaDB/MySQL, PostgreSQL, phpMyAdmin).
- Local SSL/HTTPS with a SAN certificate trusted by Chrome and Edge.
