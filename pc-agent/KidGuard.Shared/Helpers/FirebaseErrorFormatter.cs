using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Authentication;
using System.Text.Json;
using FirebaseAdmin.Auth;
using Grpc.Core;
using KidGuard.Shared.Services;

namespace KidGuard.Shared.Helpers;

/// <summary>
/// Translates raw gRPC, Firebase Admin, Firestore, JSON, and network exceptions into concise,
/// actionable Vietnamese messages for parents and setup wizards.
/// </summary>
public static class FirebaseErrorFormatter
{
    public static string FormatFriendlyError(Exception? ex)
    {
        if (ex is null)
        {
            return "Đã xảy ra lỗi không xác định khi kết nối Firebase. Vui lòng thử lại.";
        }

        Exception unwrapped = UnwrapException(ex);

        if (unwrapped is FileNotFoundException || unwrapped is DirectoryNotFoundException)
        {
            return "Không tìm thấy tệp khóa firebase-admin.json. Hãy chọn lại tệp Service Account từ Firebase Console (Project Settings -> Service accounts).";
        }

        if (unwrapped is JsonException)
        {
            return "Tệp cấu hình Firebase (firebase-admin.json) không đúng định dạng JSON hợp lệ. Hãy tải lại tệp khóa gốc từ Firebase Console.";
        }

        if (unwrapped is UnauthorizedAccessException)
        {
            return "Không có quyền đọc tệp cấu hình Firebase. Hãy chạy bằng quyền Quản trị (Administrator) hoặc kiểm tra quyền thư mục C:\\ProgramData\\KidGuard.";
        }

        if (unwrapped is FirebaseRestAuthException restAuthEx)
        {
            return restAuthEx.Message;
        }

        if (unwrapped is FirestoreRestException restFsEx)
        {
            return restFsEx.StatusCode switch
            {
                HttpStatusCode.Forbidden => "Không có quyền truy cập Cloud Firestore (PermissionDenied). Hãy kiểm tra Firestore Rules hoặc đăng nhập lại tài khoản phụ huynh.",
                HttpStatusCode.Unauthorized => "Phiên đăng nhập Cloud đã hết hạn (Unauthenticated). Vui lòng đăng nhập lại tài khoản phụ huynh.",
                HttpStatusCode.ServiceUnavailable => "Không thể kết nối tới máy chủ Firebase (Unavailable). Vui lòng kiểm tra kết nối Internet hoặc tường lửa rồi thử lại.",
                HttpStatusCode.GatewayTimeout or HttpStatusCode.RequestTimeout => "Kết nối tới Firebase quá thời gian chờ. Vui lòng kiểm tra mạng Internet và thử lại.",
                HttpStatusCode.NotFound => "Không tìm thấy dữ liệu hoặc cơ sở dữ liệu Cloud Firestore trên dự án Firebase.",
                _ => FormatFriendlyError($"{restFsEx.FirestoreStatus} {restFsEx.Message}")
            };
        }

        if (unwrapped is FirebaseAuthException authEx)
        {
            if (authEx.AuthErrorCode == AuthErrorCode.UserNotFound)
            {
                return "Không tìm thấy tài khoản phụ huynh với email này trên Firebase Auth. Hãy kiểm tra lại email hoặc tạo tài khoản trong mục Authentication.";
            }

            return FormatFriendlyError(authEx.Message);
        }

        if (unwrapped is RpcException rpcEx)
        {
            string combinedRpc = $"{rpcEx.StatusCode}: {rpcEx.Status.Detail} {rpcEx.Message}";
            string byText = MatchKnownPatterns(combinedRpc);
            if (!string.IsNullOrEmpty(byText))
            {
                return byText;
            }

            return rpcEx.StatusCode switch
            {
                StatusCode.PermissionDenied => "Không có quyền truy cập Cloud Firestore (PermissionDenied). Hãy kiểm tra Firestore Rules hoặc quyền của tệp khóa firebase-admin.json.",
                StatusCode.Unauthenticated => "Xác thực Firebase thất bại (Unauthenticated). Hãy kiểm tra đồng hồ hệ thống Windows và tạo lại tệp khóa firebase-admin.json.",
                StatusCode.Unavailable => "Không thể kết nối tới máy chủ Firebase (Unavailable). Vui lòng kiểm tra kết nối Internet hoặc tường lửa rồi thử lại.",
                StatusCode.DeadlineExceeded => "Kết nối tới Firebase quá thời gian chờ (DeadlineExceeded). Vui lòng kiểm tra mạng Internet và thử lại.",
                StatusCode.NotFound => "Không tìm thấy cơ sở dữ liệu Cloud Firestore trên dự án Firebase. Hãy mở Firebase Console -> Firestore Database và nhấn Tạo cơ sở dữ liệu.",
                _ => FormatFallback(rpcEx.Status.Detail ?? rpcEx.Message)
            };
        }

        if (unwrapped is AuthenticationException || HasInnerException<AuthenticationException>(ex))
        {
            return "Lỗi chứng thực bảo mật SSL/TLS khi kết nối tới Firebase. Hãy kiểm tra ngày giờ hệ thống Windows, chứng chỉ gốc hoặc phần mềm lọc HTTPS/proxy trên máy tính.";
        }

        if (unwrapped is SocketException sockEx)
        {
            if (sockEx.SocketErrorCode is SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData)
            {
                return "Không phân giải được tên miền máy chủ Firebase (lỗi DNS). Hãy kiểm tra DNS hoặc kết nối Internet rồi thử lại.";
            }

            if (sockEx.SocketErrorCode == SocketError.TimedOut)
            {
                return "Kết nối tới Firebase quá thời gian chờ. Vui lòng kiểm tra tốc độ mạng Internet và thử lại.";
            }

            return "Lỗi kết nối mạng hoặc DNS tới máy chủ Firebase. Hãy kiểm tra kết nối Internet, tường lửa hoặc proxy trên máy tính rồi thử lại.";
        }

        if (unwrapped is HttpRequestException httpEx)
        {
            if (httpEx.InnerException is AuthenticationException)
            {
                return "Lỗi chứng thực bảo mật SSL/TLS khi kết nối tới Firebase. Hãy kiểm tra ngày giờ hệ thống Windows hoặc proxy HTTPS.";
            }

            if (httpEx.InnerException is SocketException innerSock)
            {
                return FormatFriendlyError(innerSock);
            }

            string httpMsg = CollectExceptionMessages(httpEx);
            string matchedHttp = MatchKnownPatterns(httpMsg);
            if (!string.IsNullOrEmpty(matchedHttp))
            {
                return matchedHttp;
            }

            return "Lỗi kết nối mạng tới máy chủ Firebase. Hãy kiểm tra kết nối Internet hoặc tên miền/proxy rồi thử lại.";
        }

        if (unwrapped is TimeoutException || unwrapped is TaskCanceledException)
        {
            string timeoutText = CollectExceptionMessages(ex);
            if (ContainsAny(timeoutText, "Named Pipe", "KidGuard Service", "KidGuardFirebaseProxyPipe"))
            {
                return "Không nhận được phản hồi kịp thời từ dịch vụ nền KidGuardService qua Named Pipe. Hãy kiểm tra dịch vụ đang chạy và thử lại.";
            }

            return "Kết nối tới Firebase quá thời gian chờ. Vui lòng kiểm tra tốc độ mạng Internet và thử lại.";
        }

        // Inspect full exception chain text before falling back
        string fullText = CollectExceptionMessages(ex);
        return FormatFriendlyError(fullText);
    }

    public static string FormatFriendlyError(string? rawError)
    {
        if (string.IsNullOrWhiteSpace(rawError))
        {
            return "Đã xảy ra lỗi không xác định khi kết nối Firebase. Vui lòng thử lại.";
        }

        string matched = MatchKnownPatterns(rawError);
        if (!string.IsNullOrEmpty(matched))
        {
            return matched;
        }

        return FormatFallback(rawError);
    }

    private static string MatchKnownPatterns(string text)
    {
        if (ContainsAny(text,
            "Cloud Firestore API has not been used",
            "SERVICE_DISABLED",
            "firestore.googleapis.com is disabled",
            "has not been used in project"))
        {
            return "Dự án Firebase chưa bật Cloud Firestore API. Hãy vào Firebase Console -> Build -> Firestore Database -> nhấn Create database (Tạo cơ sở dữ liệu), sau đó thử lại sau 1-2 phút.";
        }

        if (ContainsAny(text,
            "does not exist for project",
            "The database (default) does not exist",
            "database (default) does not exist"))
        {
            return "Chưa khởi tạo cơ sở dữ liệu Cloud Firestore trên dự án Firebase. Hãy vào Firebase Console -> Firestore Database -> nhấn Create database.";
        }

        if (ContainsAny(text,
            "firebase-admin.json",
            "project_id",
            "private_key",
            "Error reading credential",
            "Could not find file",
            "Không tìm thấy tệp chứng thực"))
        {
            return "Tệp khóa firebase-admin.json bị thiếu hoặc không hợp lệ. Hãy tải lại tệp Service Account từ Firebase Console -> Project Settings -> Service accounts.";
        }

        if (ContainsAny(text,
            "PermissionDenied",
            "PERMISSION_DENIED",
            "Missing or insufficient permissions",
            "caller does not have permission"))
        {
            return "Không có quyền truy cập Cloud Firestore (PermissionDenied). Hãy kiểm tra Firestore Rules hoặc quyền của tệp khóa firebase-admin.json.";
        }

        if (ContainsAny(text,
            "Unauthenticated",
            "UNAUTHENTICATED",
            "invalid_grant",
            "Invalid JWT Signature",
            "Invalid JWT",
            "Getting metadata from plugin failed"))
        {
            return "Xác thực Firebase thất bại (Unauthenticated). Nguyên nhân thường gặp: giờ hệ thống Windows bị lệch hoặc tệp khóa firebase-admin.json đã bị thu hồi. Hãy đồng bộ giờ Windows hoặc tải khóa mới.";
        }

        if (ContainsAny(text,
            "AuthenticationException",
            "SSL",
            "TLS",
            "trust relationship",
            "certificate"))
        {
            return "Lỗi chứng thực bảo mật SSL/TLS khi kết nối tới Firebase. Hãy kiểm tra ngày giờ hệ thống Windows, chứng chỉ gốc hoặc phần mềm lọc HTTPS/proxy.";
        }

        if (ContainsAny(text,
            "Name resolution failure",
            "No such host is known",
            "NameResolutionFailure",
            "DNS resolution failed",
            "HostNotFound"))
        {
            return "Không phân giải được tên miền máy chủ Firebase (lỗi DNS). Hãy kiểm tra DNS hoặc kết nối Internet rồi thử lại.";
        }

        if (ContainsAny(text,
            "DeadlineExceeded",
            "DEADLINE_EXCEEDED",
            "timed out",
            "timeout"))
        {
            return "Kết nối tới Firebase quá thời gian chờ (DeadlineExceeded). Vui lòng kiểm tra kết nối mạng và thử lại.";
        }

        if (ContainsAny(text,
            "Unavailable",
            "UNAVAILABLE",
            "failed to connect to all addresses",
            "SocketException",
            "HttpRequestException",
            "Unable to connect to the remote server"))
        {
            return "Không thể kết nối máy chủ Firebase (lỗi mạng). Hãy kiểm tra kết nối Internet, tường lửa hoặc proxy trên máy tính rồi thử lại.";
        }

        if (ContainsAny(text,
            "EMAIL_EXISTS",
            "EMAIL_NOT_FOUND",
            "INVALID_PASSWORD",
            "INVALID_LOGIN_CREDENTIALS",
            "WEAK_PASSWORD",
            "TOO_MANY_ATTEMPTS_TRY_LATER",
            "USER_DISABLED",
            "INVALID_REFRESH_TOKEN"))
        {
            return FirebaseRestAuthClient.TranslateAuthError(text);
        }

        if (ContainsAny(text,
            "USER_NOT_FOUND",
            "UserNotFound",
            "There is no user record"))
        {
            return "Không tìm thấy tài khoản phụ huynh trên Firebase Auth. Hãy kiểm tra lại email hoặc tạo tài khoản trong Firebase Console -> Authentication.";
        }

        if (ContainsAny(text,
            "KidGuardFirebaseProxyPipe",
            "KidGuard Service chưa kết nối",
            "Dịch vụ KidGuard chưa kết nối",
            "Named Pipe",
            "Phản hồi từ KidGuard Service"))
        {
            return "Dịch vụ nền KidGuardService chưa sẵn sàng kết nối Firebase qua Named Pipe. Hãy kiểm tra dịch vụ đang chạy và thử lại sau vài giây.";
        }

        return string.Empty;
    }

    private static Exception UnwrapException(Exception ex)
    {
        Exception current = ex;
        while (true)
        {
            if (current is AggregateException agg && agg.InnerExceptions.Count > 0)
            {
                current = agg.InnerExceptions[0];
                continue;
            }

            if (current is TargetInvocationException tie && tie.InnerException is not null)
            {
                current = tie.InnerException;
                continue;
            }

            break;
        }

        return current;
    }

    private static string CollectExceptionMessages(Exception ex)
    {
        var parts = new List<string>();
        Exception? current = ex;
        int depth = 0;
        while (current is not null && depth < 6)
        {
            if (!string.IsNullOrWhiteSpace(current.Message))
            {
                parts.Add(current.Message);
            }

            current = current.InnerException;
            depth++;
        }

        return string.Join(" | ", parts);
    }

    private static bool HasInnerException<T>(Exception ex) where T : Exception
    {
        Exception? current = ex;
        int depth = 0;
        while (current is not null && depth < 6)
        {
            if (current is T)
            {
                return true;
            }

            current = current.InnerException;
            depth++;
        }

        return false;
    }

    private static bool ContainsAny(string source, params string[] needles)
    {
        foreach (string needle in needles)
        {
            if (source.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string FormatFallback(string raw)
    {
        string firstLine = raw
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Trim();
        if (firstLine.Length > 220)
        {
            firstLine = firstLine[..217] + "...";
        }

        return $"Lỗi kết nối Firebase: {firstLine}";
    }
}
