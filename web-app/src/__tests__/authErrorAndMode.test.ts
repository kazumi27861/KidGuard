import { describe, expect, it } from 'vitest';

import { firebaseClient } from '../services/firebaseClient';
import { formatFirebaseError } from '../utils/firebaseErrorFormatter';

describe('formatFirebaseError (web-app auth mapping)', () => {
  it('suggests creating a Cloud account or switching mode on invalid-credential', () => {
    const msg = formatFirebaseError({ code: 'auth/invalid-credential' });
    expect(msg).toContain('Email hoặc mật khẩu không đúng');
    expect(msg).toContain('Tạo tài khoản mới');
    expect(msg).toContain('Chế độ Firebase riêng');
  });

  it('distinguishes network, rate-limit, operation-not-allowed, unauthorized-domain, and timeout', () => {
    expect(formatFirebaseError({ code: 'auth/network-request-failed' })).toContain('Lỗi kết nối mạng');
    expect(formatFirebaseError({ code: 'auth/too-many-requests' })).toContain('quá nhiều lần');
    expect(formatFirebaseError({ code: 'auth/operation-not-allowed' })).toContain('Sign-in method');
    expect(formatFirebaseError({ code: 'auth/unauthorized-domain' })).toContain('Authorized Domains');
    expect(formatFirebaseError({ code: 'auth/user-disabled' })).toContain('vô hiệu hóa');
    expect(formatFirebaseError({ code: 'auth/invalid-api-key' })).toContain('API Key');

    const timeoutErr = new Error('Request timed out');
    timeoutErr.name = 'TimeoutError';
    expect(formatFirebaseError(timeoutErr)).toContain('quá thời gian chờ');
  });
});

describe('firebaseClient mode persistence', () => {
  it('defaults to cloud_shared and reads stored mode safely when localStorage is absent', () => {
    expect(firebaseClient.connectionMode).toBe('cloud_shared');
    expect(firebaseClient.getStoredConnectionMode()).toBeNull();
  });
});
