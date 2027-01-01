import 'dart:convert';
import 'dart:io';

import 'package:crypto/crypto.dart';
import 'package:flutter/services.dart';

import 'firebase_config_service.dart';

/// Structured result returned by [UpdateCheckService.checkForUpdate].
class UpdateCheckResult {
  const UpdateCheckResult({
    required this.hasUpdate,
    required this.latestVersion,
    required this.releaseUrl,
    required this.message,
    this.latestComparisonVersion,
    this.apkDownloadUrl,
    this.apkAssetName,
    this.expectedSha256,
    this.apkSizeBytes,
    this.releaseNotes,
  });

  final bool hasUpdate;
  final String latestVersion;
  final String? latestComparisonVersion;
  final String releaseUrl;
  final String message;
  final String? apkDownloadUrl;
  final String? apkAssetName;
  final String? expectedSha256;
  final int? apkSizeBytes;
  final String? releaseNotes;

  bool get canDirectInstall =>
      apkDownloadUrl != null && apkDownloadUrl!.trim().isNotEmpty;
}

/// Checks GitHub Releases API for newer versions of KidGuard, verifies APK SHA-256,
/// and triggers native Android APK installation via `MethodChannel("com.kidguard.parent/updater")`.
class UpdateCheckService {
  UpdateCheckService._();

  static const String githubRepo = 'kazumi27861/KidGuard';
  static const String currentVersion = '3.3.0';
  static const String currentBuildVersion = '3.3.0+20';

  static const MethodChannel _updaterChannel = MethodChannel(
    'com.kidguard.parent/updater',
  );

  /// Extracts a full comparison version string (`major.minor.patch[+build]`)
  /// from GitHub Release metadata (`tag_name`, `name`, and `body`).
  ///
  /// Keeps [displayVersion] clean (`3.2.7`) while preserving `+build` (`3.2.7+19`)
  /// when declared either in `tag_name` or in release notes/title.
  static String extractComparisonVersion(
    Map<String, dynamic> releaseJson,
    String displayVersion,
  ) {
    final rawTag = (releaseJson['tag_name'] as String? ?? '').trim();
    final cleanedTag = rawTag.replaceFirst(RegExp(r'^[vV]'), '').trim();
    if (_parseBuildNumber(cleanedTag) != null &&
        normalizeVersion(cleanedTag) == displayVersion) {
      return '$displayVersion+${_parseBuildNumber(cleanedTag)}';
    }

    if (displayVersion.isNotEmpty) {
      final escaped = RegExp.escape(displayVersion);
      final buildPattern = RegExp(
        '(?:Android\\s+(?:App\\s+)?)?v?$escaped\\+(\\d+)',
        caseSensitive: false,
      );
      for (final field in <String?>[
        releaseJson['name'] as String?,
        releaseJson['body'] as String?,
      ]) {
        if (field == null || field.isEmpty) {
          continue;
        }
        final match = buildPattern.firstMatch(field);
        if (match != null) {
          final build = int.tryParse(match.group(1) ?? '');
          if (build != null) {
            return '$displayVersion+$build';
          }
        }
      }
    }

    return displayVersion;
  }

  /// End-to-end pure evaluation of a GitHub Release JSON payload against
  /// [installedVersion] (defaults to [currentBuildVersion]), selecting the
  /// strictly matching APK asset and resolving its SHA-256 checksum.
  static Future<UpdateCheckResult> evaluateReleaseJson(
    Map<String, dynamic> decoded, {
    String installedVersion = currentBuildVersion,
    required bool preferPublicApk,
    List<String> preferredAbis = const <String>[],
    Future<String?> Function(String url)? fetchText,
  }) async {
    final installedDisplay = normalizeVersion(installedVersion);
    final rawTag = (decoded['tag_name'] as String? ?? '').trim();
    final displayVersion = normalizeVersion(rawTag);
    final releaseUrl = (decoded['html_url'] as String? ?? '').trim();
    final releaseNotes = (decoded['body'] as String?)?.trim();

    if (displayVersion.isEmpty) {
      return UpdateCheckResult(
        hasUpdate: false,
        latestVersion: installedDisplay,
        latestComparisonVersion: installedVersion,
        releaseUrl: '',
        message: 'Không tìm thấy thông tin phiên bản mới nhất.',
      );
    }

    final comparisonVersion = extractComparisonVersion(decoded, displayVersion);
    final assets = _extractAssets(decoded['assets']);
    final selectedApk = selectApkAsset(
      assets,
      preferPublicApk: preferPublicApk,
      preferredAbis: preferredAbis,
      releaseVersion: displayVersion,
    );

    String? apkDownloadUrl;
    String? apkAssetName;
    int? apkSizeBytes;
    String? expectedSha256;

    if (selectedApk != null) {
      apkDownloadUrl =
          (selectedApk['browser_download_url'] as String?)?.trim();
      apkAssetName = (selectedApk['name'] as String?)?.trim();
      final rawSize = selectedApk['size'];
      apkSizeBytes = rawSize is num ? rawSize.toInt() : null;

      // 1. Prefer GitHub Release Asset `digest: "sha256:..."` if present.
      expectedSha256 = _extractDigestSha256(selectedApk['digest']);

      // 2. Fallback to SHA256SUMS.txt asset if available.
      if ((expectedSha256 == null || expectedSha256.isEmpty) &&
          apkAssetName != null &&
          apkAssetName.isNotEmpty &&
          fetchText != null) {
        final sumsAsset = _findSha256SumsAsset(assets);
        final sumsUrl =
            (sumsAsset?['browser_download_url'] as String?)?.trim();
        if (sumsUrl != null && sumsUrl.isNotEmpty) {
          final sumsText = await fetchText(sumsUrl);
          if (sumsText != null && sumsText.isNotEmpty) {
            expectedSha256 = parseSha256ForAsset(sumsText, apkAssetName);
          }
        }
      }
    }

    final hasUpdate = isNewerVersion(comparisonVersion, installedVersion);
    final sameSemverBuildUpdate =
        hasUpdate && displayVersion == installedDisplay;
    final labelLatest = sameSemverBuildUpdate
        ? comparisonVersion
        : displayVersion;
    final labelCurrent = sameSemverBuildUpdate
        ? installedVersion
        : installedDisplay;

    if (hasUpdate) {
      final compatWarning = selectedApk == null
          ? ' Chưa có tệp APK tương thích với kiến trúc CPU của thiết bị này.'
          : '';
      return UpdateCheckResult(
        hasUpdate: true,
        latestVersion: displayVersion,
        latestComparisonVersion: comparisonVersion,
        releaseUrl: releaseUrl,
        message:
            'Đã có phiên bản mới v$labelLatest (hiện tại: v$labelCurrent).$compatWarning',
        apkDownloadUrl: apkDownloadUrl,
        apkAssetName: apkAssetName,
        expectedSha256: expectedSha256,
        apkSizeBytes: apkSizeBytes,
        releaseNotes: releaseNotes,
      );
    }

    return UpdateCheckResult(
      hasUpdate: false,
      latestVersion: displayVersion,
      latestComparisonVersion: comparisonVersion,
      releaseUrl: releaseUrl,
      message: 'Bạn đang dùng phiên bản mới nhất (v$installedVersion).',
      apkDownloadUrl: apkDownloadUrl,
      apkAssetName: apkAssetName,
      expectedSha256: expectedSha256,
      apkSizeBytes: apkSizeBytes,
      releaseNotes: releaseNotes,
    );
  }

  static Future<UpdateCheckResult> checkForUpdate({
    bool? preferPublicApk,
    String installedVersion = currentBuildVersion,
  }) async {
    final repo = githubRepo.trim();
    if (repo.isEmpty || repo.contains('YOUR_USERNAME')) {
      return const UpdateCheckResult(
        hasUpdate: false,
        latestVersion: currentVersion,
        latestComparisonVersion: currentBuildVersion,
        releaseUrl: '',
        message:
            'Đang sử dụng KidGuard v$currentBuildVersion. Chưa cấu hình địa chỉ GitHub Releases để kiểm tra tự động.',
      );
    }

    final client = HttpClient()..connectionTimeout = const Duration(seconds: 12);
    try {
      final uri = Uri.parse(
        'https://api.github.com/repos/$repo/releases/latest',
      );
      final request = await client.getUrl(uri);
      request.headers.set(
        HttpHeaders.userAgentHeader,
        'KidGuard-Parent/$currentVersion',
      );
      request.headers.set(
        HttpHeaders.acceptHeader,
        'application/vnd.github+json',
      );

      final response = await request.close().timeout(
        const Duration(seconds: 12),
      );
      final body = await response.transform(utf8.decoder).join();

      if (response.statusCode != HttpStatus.ok) {
        return UpdateCheckResult(
          hasUpdate: false,
          latestVersion: currentVersion,
          latestComparisonVersion: currentBuildVersion,
          releaseUrl: '',
          message:
              'Không thể kiểm tra cập nhật lúc này (mã phản hồi ${response.statusCode}).',
        );
      }

      final decoded = jsonDecode(body);
      if (decoded is! Map<String, dynamic>) {
        return const UpdateCheckResult(
          hasUpdate: false,
          latestVersion: currentVersion,
          latestComparisonVersion: currentBuildVersion,
          releaseUrl: '',
          message: 'Dữ liệu phản hồi từ máy chủ cập nhật không hợp lệ.',
        );
      }

      final usePublic =
          preferPublicApk ??
          FirebaseConfigService.instance.hasSavedDynamicConfig;
      final preferredAbis = await resolveSupportedAbis();

      return await evaluateReleaseJson(
        decoded,
        installedVersion: installedVersion,
        preferPublicApk: usePublic,
        preferredAbis: preferredAbis,
        fetchText: (url) => _fetchTextBestEffort(client, url),
      );
    } catch (_) {
      return const UpdateCheckResult(
        hasUpdate: false,
        latestVersion: currentVersion,
        latestComparisonVersion: currentBuildVersion,
        releaseUrl: '',
        message:
            'Không thể kết nối máy chủ kiểm tra cập nhật. Vui lòng thử lại sau.',
      );
    } finally {
      client.close(force: true);
    }
  }

  /// Streams the release APK to the Android cache directory, verifies SHA-256 when provided,
  /// and invokes the native Android package installer via [FileProvider].
  static Future<void> downloadAndVerifyApk(
    UpdateCheckResult result, {
    required void Function(double progress) onProgress,
    void Function(String stage)? onStageChanged,
  }) async {
    final downloadUrl = result.apkDownloadUrl?.trim() ?? '';
    if (downloadUrl.isEmpty) {
      throw const FormatException(
        'Bản phát hành chưa có tệp APK tải trực tiếp. Hãy mở trên trình duyệt.',
      );
    }

    onStageChanged?.call('Đang chuẩn bị tải tệp APK...');
    onProgress(0.0);

    final cacheDirPath = await _resolveCacheDirectoryPath();
    final safeVersion = result.latestVersion.replaceAll(
      RegExp(r'[^0-9A-Za-z._-]'),
      '_',
    );
    final apkFile = File(
      '$cacheDirPath${Platform.pathSeparator}kidguard_update_$safeVersion.apk',
    );
    if (await apkFile.exists()) {
      await apkFile.delete();
    }

    final client = HttpClient()..connectionTimeout = const Duration(seconds: 20);
    IOSink? sink;
    try {
      final request = await client.getUrl(Uri.parse(downloadUrl));
      request.followRedirects = true;
      request.headers.set(
        HttpHeaders.userAgentHeader,
        'KidGuard-Parent/$currentVersion',
      );

      final response = await request.close().timeout(
        const Duration(seconds: 30),
      );
      if (response.statusCode != HttpStatus.ok) {
        throw FormatException(
          'Không thể tải tệp APK (mã máy chủ ${response.statusCode}).',
        );
      }

      final totalBytes = response.contentLength > 0
          ? response.contentLength
          : (result.apkSizeBytes ?? 0);
      var receivedBytes = 0;

      onStageChanged?.call('Đang tải tệp APK...');
      sink = apkFile.openWrite();
      await for (final chunk in response) {
        sink.add(chunk);
        receivedBytes += chunk.length;
        if (totalBytes > 0) {
          onProgress((receivedBytes / totalBytes).clamp(0.0, 0.98));
        }
      }
      await sink.flush();
      await sink.close();
      sink = null;

      onProgress(0.99);
      onStageChanged?.call('Đang kiểm tra mã toàn vẹn SHA-256...');

      final expected = result.expectedSha256?.trim().toLowerCase() ?? '';
      if (expected.isNotEmpty) {
        final digest = await sha256.bind(apkFile.openRead()).first;
        final actual = digest.toString().toLowerCase();
        if (actual != expected) {
          if (await apkFile.exists()) {
            await apkFile.delete();
          }
          throw const FormatException(
            'Tệp APK tải về không khớp mã kiểm tra SHA-256! '
            'Đã tự động xóa tệp để đảm bảo an toàn. Vui lòng thử lại hoặc tải từ trình duyệt.',
          );
        }
      }

      onProgress(1.0);
      onStageChanged?.call('Đang mở trình cài đặt Android...');

      await _updaterChannel.invokeMethod<void>(
        'installApk',
        <String, dynamic>{'path': apkFile.path},
      );
    } catch (e) {
      if (sink != null) {
        try {
          await sink.close();
        } catch (_) {}
      }
      if (e is FormatException) {
        rethrow;
      }
      if (e is PlatformException) {
        throw FormatException(
          e.message?.trim().isNotEmpty == true
              ? e.message!.trim()
              : 'Không thể mở trình cài đặt APK. Hãy kiểm tra quyền "Cài đặt ứng dụng không xác định".',
        );
      }
      throw FormatException('Tải hoặc cài đặt bản cập nhật thất bại: $e');
    } finally {
      client.close(force: true);
    }
  }

  /// Opens [url] in the system browser via native Android Intent.
  static Future<bool> openUrlInBrowser(String url) async {
    final trimmed = url.trim();
    if (trimmed.isEmpty) {
      return false;
    }
    try {
      final opened = await _updaterChannel.invokeMethod<bool>(
        'openUrl',
        <String, dynamic>{'url': trimmed},
      );
      return opened == true;
    } catch (_) {
      return false;
    }
  }

  static Future<String> _resolveCacheDirectoryPath() async {
    try {
      final path = await _updaterChannel.invokeMethod<String>('getCacheDir');
      if (path != null && path.trim().isNotEmpty) {
        return path.trim();
      }
    } catch (_) {
      // Fallback to system temp directory (e.g. during non-Android tests).
    }
    return Directory.systemTemp.path;
  }

  static List<Map<String, dynamic>> _extractAssets(Object? rawAssets) {
    if (rawAssets is! List) {
      return const <Map<String, dynamic>>[];
    }
    return rawAssets
        .whereType<Map<dynamic, dynamic>>()
        .map((m) => Map<String, dynamic>.from(m))
        .toList(growable: false);
  }

  /// Resolves the device's supported Android ABIs in preference order.
  static Future<List<String>> resolveSupportedAbis() async {
    try {
      final abis = await _updaterChannel.invokeMethod<List<dynamic>>(
        'getSupportedAbis',
      );
      if (abis != null && abis.isNotEmpty) {
        return abis
            .whereType<String>()
            .map((e) => e.trim())
            .where((e) => e.isNotEmpty)
            .toList(growable: false);
      }
    } catch (_) {
      // Fallback on non-Android or unit-test environments.
    }
    return const <String>[];
  }

  /// Maps an Android ABI string to KidGuard's per-ABI release filename suffix.
  static String? abiAssetSuffixFor(String abi) {
    switch (abi.trim().toLowerCase()) {
      case 'arm64-v8a':
      case 'arm64':
      case 'aarch64':
        return 'arm64';
      case 'armeabi-v7a':
      case 'armeabi':
      case 'armv7':
        return 'armv7';
      case 'x86_64':
        return 'x86_64';
      default:
        return null;
    }
  }

  /// Picks the right APK asset strictly matching both channel (Public vs Internal)
  /// and CPU ABI (falling back only to a verified Universal APK — never crossing channels
  /// or handing an ARM64-only package to an ARMv7/x86_64 device).
  static Map<String, dynamic>? selectApkAsset(
    List<Map<String, dynamic>> assets, {
    required bool preferPublicApk,
    List<String> preferredAbis = const <String>[],
    String? releaseVersion,
  }) {
    final prefix = preferPublicApk
        ? 'KidGuard-Parent-Public'
        : 'KidGuard-Parent';
    final prefixLower = prefix.toLowerCase();

    bool isChannelMatch(String nameLower) {
      if (!nameLower.endsWith('.apk') || !nameLower.startsWith(prefixLower)) {
        return false;
      }
      final isPublicAsset = nameLower.startsWith('kidguard-parent-public');
      return isPublicAsset == preferPublicApk;
    }

    Map<String, dynamic>? findByName(String target) {
      final targetLower = target.toLowerCase();
      if (!isChannelMatch(targetLower)) {
        return null;
      }
      for (final asset in assets) {
        final name = (asset['name'] as String? ?? '').trim().toLowerCase();
        if (name == targetLower) {
          return asset;
        }
      }
      return null;
    }

    final cleanVer = (releaseVersion ?? '')
        .trim()
        .replaceFirst(RegExp(r'^[vV]'), '')
        .split('+')
        .first
        .trim();

    final normalizedAbis = preferredAbis
        .map(abiAssetSuffixFor)
        .whereType<String>()
        .toList(growable: false);
    final supportsArm64 = normalizedAbis.contains('arm64');

    // 1. Strict ABI match (versioned first, then unversioned) in device ABI priority order.
    for (final suffix in normalizedAbis) {
      if (cleanVer.isNotEmpty) {
        final versionedAbi =
            findByName('$prefix-v$cleanVer-$suffix.apk') ??
            findByName('${prefix}_v${cleanVer}_$suffix.apk') ??
            findByName('$prefix-$cleanVer-$suffix.apk');
        if (versionedAbi != null) {
          return versionedAbi;
        }
      }
      final unversionedAbi = findByName('$prefix-$suffix.apk');
      if (unversionedAbi != null) {
        return unversionedAbi;
      }
    }

    // 2. Legacy v3.2.6 ARM64-only versioned single APK (`-v3.2.6.apk`): ONLY allowed on ARM64 devices.
    if (cleanVer.isNotEmpty && supportsArm64) {
      final versionedArm64Legacy =
          findByName('$prefix-v$cleanVer.apk') ??
          findByName('${prefix}_v$cleanVer.apk') ??
          findByName('$prefix-$cleanVer.apk');
      if (versionedArm64Legacy != null) {
        return versionedArm64Legacy;
      }
    }

    // 3. Verified Universal fallback (same channel only).
    if (cleanVer.isNotEmpty) {
      final versionedUniversal =
          findByName('$prefix-v$cleanVer-universal.apk') ??
          findByName('${prefix}_v${cleanVer}_universal.apk');
      if (versionedUniversal != null) {
        return versionedUniversal;
      }
    }
    final universalApk =
        findByName('$prefix-universal.apk') ?? findByName('$prefix.apk');
    if (universalApk != null) {
      return universalApk;
    }

    // Never cross channels or return an unverified arbitrary .apk.
    return null;
  }

  static Map<String, dynamic>? _findSha256SumsAsset(
    List<Map<String, dynamic>> assets,
  ) {
    for (final asset in assets) {
      final name = (asset['name'] as String? ?? '').trim().toLowerCase();
      if (name == 'sha256sums.txt' || name.contains('sha256')) {
        return asset;
      }
    }
    return null;
  }

  static String? _extractDigestSha256(Object? rawDigest) {
    if (rawDigest is! String) {
      return null;
    }
    final cleaned = rawDigest.trim().toLowerCase();
    final match = RegExp(r'^(?:sha256:)?([a-f0-9]{64})$').firstMatch(cleaned);
    return match?.group(1);
  }

  static Future<String?> _fetchTextBestEffort(
    HttpClient client,
    String url,
  ) async {
    try {
      final request = await client.getUrl(Uri.parse(url));
      request.followRedirects = true;
      request.headers.set(
        HttpHeaders.userAgentHeader,
        'KidGuard-Parent/$currentVersion',
      );
      final response = await request.close().timeout(
        const Duration(seconds: 10),
      );
      if (response.statusCode != HttpStatus.ok) {
        return null;
      }
      return await response.transform(utf8.decoder).join();
    } catch (_) {
      return null;
    }
  }

  /// Parses a standard `SHA256SUMS.txt` file and returns the 64-char lowercase hex hash
  /// matching [assetName] (case-insensitive, supports `*file` and `./dir/file` paths).
  static String? parseSha256ForAsset(String sumsContent, String assetName) {
    final targetName = assetName.trim().toLowerCase();
    if (targetName.isEmpty || sumsContent.trim().isEmpty) {
      return null;
    }

    final linePattern = RegExp(r'^([a-fA-F0-9]{64})\s+\*?(.+)$');
    for (final rawLine in LineSplitter.split(sumsContent)) {
      final line = rawLine.trim();
      if (line.isEmpty || line.startsWith('#')) {
        continue;
      }
      final match = linePattern.firstMatch(line);
      if (match == null) {
        continue;
      }
      final hash = match.group(1)!.toLowerCase();
      var fileEntry = match.group(2)!.trim();
      if (fileEntry.startsWith('*')) {
        fileEntry = fileEntry.substring(1).trim();
      }
      // Compare basename so `./dist/KidGuard-Parent-Public.apk` matches `KidGuard-Parent-Public.apk`.
      final normalizedPath = fileEntry.replaceAll('\\', '/');
      final baseName = normalizedPath.split('/').last.trim().toLowerCase();
      if (baseName == targetName || normalizedPath.toLowerCase() == targetName) {
        return hash;
      }
    }
    return null;
  }

  static String normalizeVersion(String raw) {
    var cleaned = raw.trim();
    if (cleaned.startsWith('v') || cleaned.startsWith('V')) {
      cleaned = cleaned.substring(1);
    }
    final plusIdx = cleaned.indexOf('+');
    if (plusIdx >= 0) {
      cleaned = cleaned.substring(0, plusIdx);
    }
    final dashIdx = cleaned.indexOf('-');
    if (dashIdx >= 0) {
      cleaned = cleaned.substring(0, dashIdx);
    }
    return cleaned.trim();
  }

  /// Returns true when [latest] is strictly newer than [current] using semantic versioning
  /// and optional `+buildNumber` tie-breaking (e.g. `3.2.6+18` > `3.2.6+17`).
  static bool isNewerVersion(String latest, String current) {
    final latestParts = _parseSemverParts(normalizeVersion(latest));
    final currentParts = _parseSemverParts(normalizeVersion(current));
    final maxLen = latestParts.length > currentParts.length
        ? latestParts.length
        : currentParts.length;

    for (var i = 0; i < maxLen; i++) {
      final l = i < latestParts.length ? latestParts[i] : 0;
      final c = i < currentParts.length ? currentParts[i] : 0;
      if (l != c) {
        return l > c;
      }
    }

    final latestBuild = _parseBuildNumber(latest);
    final currentBuild = _parseBuildNumber(current);
    if (latestBuild != null && currentBuild != null) {
      return latestBuild > currentBuild;
    }
    return false;
  }

  static int? _parseBuildNumber(String raw) {
    final plusIdx = raw.indexOf('+');
    if (plusIdx < 0 || plusIdx == raw.length - 1) {
      return null;
    }
    return int.tryParse(raw.substring(plusIdx + 1).trim());
  }

  static List<int> _parseSemverParts(String version) {
    return version
        .split('.')
        .map((segment) => int.tryParse(segment.trim()) ?? 0)
        .toList(growable: false);
  }
}
