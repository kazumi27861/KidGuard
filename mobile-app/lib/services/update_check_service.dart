import 'dart:convert';
import 'dart:io';

/// Structured result returned by [UpdateCheckService.checkForUpdate].
class UpdateCheckResult {
  const UpdateCheckResult({
    required this.hasUpdate,
    required this.latestVersion,
    required this.releaseUrl,
    required this.message,
  });

  final bool hasUpdate;
  final String latestVersion;
  final String releaseUrl;
  final String message;
}

/// Checks GitHub Releases API for newer versions of KidGuard without extra HTTP packages.
class UpdateCheckService {
  UpdateCheckService._();

  static const String githubRepo = 'kazumi27861/KidGuard';
  static const String currentVersion = '2.0.0';
  static const String currentBuildVersion = '2.0.0+4';

  static Future<UpdateCheckResult> checkForUpdate() async {
    final repo = githubRepo.trim();
    if (repo.isEmpty || repo.contains('YOUR_USERNAME')) {
      return const UpdateCheckResult(
        hasUpdate: false,
        latestVersion: currentVersion,
        releaseUrl: '',
        message:
            'Đang sử dụng KidGuard v$currentVersion. Chưa cấu hình địa chỉ GitHub Releases để kiểm tra tự động.',
      );
    }

    final client = HttpClient()..connectionTimeout = const Duration(seconds: 10);
    try {
      final uri = Uri.parse(
        'https://api.github.com/repos/$repo/releases/latest',
      );
      final request = await client.getUrl(uri);
      request.headers.set(HttpHeaders.userAgentHeader, 'KidGuard-Parent/$currentVersion');
      request.headers.set(HttpHeaders.acceptHeader, 'application/vnd.github+json');

      final response = await request.close().timeout(
        const Duration(seconds: 10),
      );
      final body = await response.transform(utf8.decoder).join();

      if (response.statusCode != HttpStatus.ok) {
        return UpdateCheckResult(
          hasUpdate: false,
          latestVersion: currentVersion,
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
          releaseUrl: '',
          message: 'Dữ liệu phản hồi từ máy chủ cập nhật không hợp lệ.',
        );
      }

      final rawTag = (decoded['tag_name'] as String? ?? '').trim();
      final latestVersion = _normalizeVersion(rawTag);
      final releaseUrl = (decoded['html_url'] as String? ?? '').trim();

      if (latestVersion.isEmpty) {
        return const UpdateCheckResult(
          hasUpdate: false,
          latestVersion: currentVersion,
          releaseUrl: '',
          message: 'Không tìm thấy thông tin phiên bản mới nhất.',
        );
      }

      if (_isNewerVersion(latestVersion, currentVersion)) {
        return UpdateCheckResult(
          hasUpdate: true,
          latestVersion: latestVersion,
          releaseUrl: releaseUrl,
          message:
              'Đã có phiên bản mới v$latestVersion (hiện tại: v$currentVersion).',
        );
      }

      return UpdateCheckResult(
        hasUpdate: false,
        latestVersion: latestVersion,
        releaseUrl: releaseUrl,
        message: 'Bạn đang dùng phiên bản mới nhất (v$currentVersion).',
      );
    } catch (_) {
      return const UpdateCheckResult(
        hasUpdate: false,
        latestVersion: currentVersion,
        releaseUrl: '',
        message:
            'Không thể kết nối máy chủ kiểm tra cập nhật. Vui lòng thử lại sau.',
      );
    } finally {
      client.close(force: true);
    }
  }

  static String _normalizeVersion(String raw) {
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

  static bool _isNewerVersion(String latest, String current) {
    final latestParts = _parseSemverParts(latest);
    final currentParts = _parseSemverParts(current);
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
    return false;
  }

  static List<int> _parseSemverParts(String version) {
    return version
        .split('.')
        .map((segment) => int.tryParse(segment.trim()) ?? 0)
        .toList(growable: false);
  }
}
