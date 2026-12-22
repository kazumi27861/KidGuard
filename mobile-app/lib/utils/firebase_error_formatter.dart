import 'dart:async';
import 'dart:io';

import 'package:firebase_auth/firebase_auth.dart';
import 'package:flutter/services.dart';

/// Translates Firebase, Auth, Firestore, network, and platform errors into
/// clear, actionable Vietnamese messages for parents.
class FirebaseErrorFormatter {
  FirebaseErrorFormatter._();

  static String format(
    Object error, {
    String fallback = 'Đã xảy ra lỗi không mong muốn. Vui lòng thử lại.',
  }) {
    if (error is FormatException) {
      final msg = error.message.trim();
      if (msg.isNotEmpty) {
        return msg;
      }
    }

    if (error is StateError) {
      final msg = error.message.trim();
      if (msg.isNotEmpty) {
        return msg;
      }
    }

    if (error is SocketException || error is HandshakeException) {
      return 'Không có kết nối mạng hoặc không thể liên hệ máy chủ. Vui lòng kiểm tra Wi-Fi/4G rồi thử lại.';
    }

    if (error is TimeoutException) {
      return 'Kết nối tới máy chủ quá thời gian chờ. Vui lòng kiểm tra mạng và thử lại.';
    }

    if (error is FirebaseAuthException) {
      return _formatAuthException(error);
    }

    if (error is FirebaseException) {
      return _formatFirebaseException(error);
    }

    if (error is PlatformException) {
      final byCode = _matchKnownErrorText('${error.code} ${error.message ?? ''}');
      if (byCode != null) {
        return byCode;
      }
      final msg = error.message?.trim() ?? '';
      if (msg.isNotEmpty) {
        return msg;
      }
    }

    final raw = error.toString().trim();
    final matched = _matchKnownErrorText(raw);
    if (matched != null) {
      return matched;
    }

    if (raw.isEmpty) {
      return fallback;
    }
    return fallback;
  }

  static String _formatAuthException(FirebaseAuthException e) {
    final code = e.code.trim().toLowerCase();
    switch (code) {
      case 'invalid-email':
        return 'Địa chỉ email không hợp lệ. Vui lòng kiểm tra lại định dạng email.';
      case 'user-not-found':
      case 'wrong-password':
      case 'invalid-credential':
      case 'invalid-login-credentials':
        return 'Email hoặc mật khẩu không đúng. Nếu bạn mới dùng Cloud gia đình lần đầu (hoặc trước đây tạo tài khoản trên Firebase riêng), hãy chuyển sang tab Tạo tài khoản mới hoặc chọn Chế độ Firebase riêng ở bên dưới.';
      case 'user-disabled':
        return 'Tài khoản phụ huynh này đã bị vô hiệu hóa trên Firebase.';
      case 'too-many-requests':
        return 'Bạn đã thử đăng nhập sai quá nhiều lần. Vui lòng đợi ít phút rồi thử lại.';
      case 'network-request-failed':
        return 'Không có kết nối mạng. Vui lòng kiểm tra Wi-Fi hoặc 4G rồi thử lại.';
      case 'operation-not-allowed':
        return 'Chưa bật đăng nhập Email/Mật khẩu trong Firebase Console (Authentication → Sign-in method).';
      case 'email-already-in-use':
        return 'Địa chỉ email này đã được đăng ký trước đó.';
      case 'weak-password':
        return 'Mật khẩu quá yếu (cần ít nhất 6 ký tự).';
      case 'invalid-api-key':
      case 'app-not-authorized':
        return 'Khóa cấu hình Firebase (API Key / App ID) không hợp lệ. Hãy quét lại mã QR từ PC hoặc nạp lại tệp google-services.json.';
      default:
        final matched = _matchKnownErrorText('${e.code} ${e.message ?? ''}');
        if (matched != null) {
          return matched;
        }
        return 'Không thể đăng nhập (${e.code}). Vui lòng kiểm tra lại thông tin tài khoản.';
    }
  }

  static String _formatFirebaseException(FirebaseException e) {
    final code = e.code.trim().toLowerCase();
    switch (code) {
      case 'permission-denied':
        return 'Không có quyền truy cập dữ liệu Firestore (permission-denied). Hãy kiểm tra Firestore Rules và đảm bảo bạn đã đăng nhập đúng tài khoản phụ huynh.';
      case 'unavailable':
        return 'Không thể kết nối tới máy chủ Firebase (unavailable). Vui lòng kiểm tra kết nối Wi-Fi/4G và thử lại.';
      case 'unauthenticated':
        return 'Phiên đăng nhập đã hết hạn. Vui lòng đăng xuất và đăng nhập lại.';
      case 'not-found':
        return 'Không tìm thấy dữ liệu trên máy chủ Firebase. Hãy chắc chắn đã tạo Firestore Database trong Firebase Console.';
      case 'failed-precondition':
        return 'Cơ sở dữ liệu Firestore chưa sẵn sàng hoặc thiếu chỉ mục (failed-precondition).';
      case 'resource-exhausted':
        return 'Dự án Firebase đã vượt hạn mức miễn phí trong ngày. Vui lòng thử lại sau.';
      case 'deadline-exceeded':
        return 'Kết nối tới máy chủ Firebase quá thời gian chờ. Vui lòng kiểm tra mạng và thử lại.';
      case 'aborted':
      case 'cancelled':
        return 'Thao tác đồng bộ đã bị gián đoạn. Vui lòng thử lại.';
      case 'duplicate-app':
        return 'Dự án Firebase đã được khởi tạo trước đó.';
      default:
        final matched = _matchKnownErrorText('${e.code} ${e.message ?? ''}');
        if (matched != null) {
          return matched;
        }
        return 'Lỗi máy chủ Firebase (${e.code}). Vui lòng thử lại sau.';
    }
  }

  static String? _matchKnownErrorText(String raw) {
    final lower = raw.toLowerCase();
    if (lower.contains('cloud firestore api') ||
        lower.contains('firestore.googleapis.com') ||
        lower.contains('api has not been used in project')) {
      return 'Cloud Firestore API chưa được bật trên dự án Firebase. Hãy mở Firebase Console → Firestore Database → Create database rồi thử lại.';
    }
    if (lower.contains('permission-denied') ||
        lower.contains('permission_denied') ||
        lower.contains('missing or insufficient permissions')) {
      return 'Không có quyền truy cập dữ liệu Firestore (permission-denied). Hãy kiểm tra Firestore Rules và đăng nhập đúng tài khoản phụ huynh.';
    }
    if (lower.contains('invalid-credential') ||
        lower.contains('user-not-found') ||
        lower.contains('wrong-password')) {
      return 'Email hoặc mật khẩu không đúng. Vui lòng kiểm tra lại thông tin đăng nhập.';
    }
    if (lower.contains('network-request-failed') ||
        lower.contains('socketexception') ||
        lower.contains('failed host lookup') ||
        lower.contains('network is unreachable') ||
        lower.contains('unable to resolve host')) {
      return 'Không có kết nối mạng. Vui lòng kiểm tra Wi-Fi/4G rồi thử lại.';
    }
    if (lower.contains('unavailable')) {
      return 'Không thể kết nối tới máy chủ Firebase (unavailable). Vui lòng kiểm tra mạng và thử lại.';
    }
    if (lower.contains('no firebase app') ||
        lower.contains('default firebaseapp is not initialized')) {
      return 'Ứng dụng chưa kết nối dự án Firebase. Vui lòng quét mã QR từ máy tính hoặc nạp tệp google-services.json.';
    }
    if (lower.contains('service_not_available') ||
        lower.contains('fis_auth_error')) {
      return 'Dịch vụ thông báo đẩy (Google Play Services / FCM) đang tạm thời không khả dụng. Hãy kiểm tra kết nối mạng và thử đồng bộ lại.';
    }
    return null;
  }
}
