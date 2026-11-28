# Changelog

Every release of Monrak Desktop Server, newest first. All three editions (Lite, Pro, Go) share one version number.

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
