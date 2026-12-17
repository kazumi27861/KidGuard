export function formatFirebaseError(
  error: unknown,
  fallback = 'Đã xảy ra lỗi không xác định. Vui lòng thử lại.',
): string {
  if (!error) return fallback;
  const errObj = error as { code?: string; message?: string };
  const code = (errObj.code || '').toLowerCase();
  const msg = errObj.message || (typeof error === 'string' ? error : '');

  switch (code) {
    case 'auth/invalid-email':
      return 'Địa chỉ email không hợp lệ.';
    case 'auth/user-not-found':
      return 'Không tìm thấy tài khoản với email này.';
    case 'auth/wrong-password':
    case 'auth/invalid-credential':
      return 'Email hoặc mật khẩu không đúng.';
    case 'auth/email-already-in-use':
      return 'Email này đã được đăng ký tài khoản.';
    case 'auth/weak-password':
      return 'Mật khẩu quá yếu. Vui lòng nhập ít nhất 6 ký tự.';
    case 'auth/too-many-requests':
      return 'Bạn đã thử quá nhiều lần. Vui lòng đợi ít phút rồi thử lại.';
    case 'auth/network-request-failed':
      return 'Lỗi kết nối mạng. Vui lòng kiểm tra Internet hoặc tên miền đã cấp phép trong Firebase Auth.';
    case 'auth/unauthorized-domain':
      return 'Tên miền web hiện tại chưa được thêm vào Authorized Domains trong Firebase Authentication.';
    case 'permission-denied':
    case 'firestore/permission-denied':
      return 'Không có quyền truy cập Firestore. Hãy kiểm tra lại đăng nhập và Security Rules.';
    default:
      break;
  }

  if (msg) {
    if (/unauthorized-domain/i.test(msg)) {
      return 'Tên miền web hiện tại chưa được thêm vào Authorized Domains trong Firebase Authentication.';
    }
    if (/permission-denied|insufficient permissions/i.test(msg)) {
      return 'Không có quyền truy cập Firestore. Hãy kiểm tra lại Security Rules.';
    }
    if (/network|failed to fetch|offline/i.test(msg)) {
      return 'Không thể kết nối máy chủ Firebase. Vui lòng kiểm tra Internet.';
    }
    return msg;
  }

  return fallback;
}
