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
    case 'auth/wrong-password':
    case 'auth/invalid-credential':
      return 'Email hoặc mật khẩu không đúng. Nếu bạn mới dùng Cloud gia đình lần đầu (hoặc trước đây tạo tài khoản trên Firebase riêng), hãy chuyển sang tab Tạo tài khoản mới hoặc chọn Chế độ Firebase riêng ở bên dưới.';
    case 'auth/operation-not-allowed':
      return 'Chưa bật đăng nhập Email/Mật khẩu trong Firebase Console (Authentication → Sign-in method).';
    case 'auth/user-disabled':
      return 'Tài khoản phụ huynh này đã bị vô hiệu hóa trên Firebase.';
    case 'auth/invalid-api-key':
    case 'auth/app-not-authorized':
      return 'Khóa cấu hình Firebase (API Key / App ID) không hợp lệ. Hãy quét lại mã QR từ PC hoặc nạp lại cấu hình.';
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
    if (/timed out|timeout|quá thời gian chờ/i.test(msg) || (errObj as { name?: string }).name === 'TimeoutError') {
      return 'Kết nối tới máy chủ quá thời gian chờ. Vui lòng kiểm tra mạng và thử lại.';
    }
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
