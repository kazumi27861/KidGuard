import { useEffect, useRef, useState, type ChangeEvent, type FormEvent, type ReactNode } from 'react';
import { signOut } from 'firebase/auth';
import {
  Bell,
  BellRing,
  Cloud,
  Copy,
  Download,
  FileJson,
  KeyRound,
  Loader2,
  Lock,
  LogOut,
  Monitor,
  Moon,
  QrCode,
  RefreshCw,
  Save,
  Server,
  ShieldCheck,
  Sliders,
  Sun,
  Upload,
  UserCheck,
  X,
} from 'lucide-react';

import {
  AdaptiveFourTabBar,
  CompactSectionHeader,
  SelectionSheet,
  SettingsGroup,
  SettingsRow,
} from '../components/CompactSettings';
import { QrScannerModal } from '../components/QrScannerModal';
import { TotpCodeDisplay } from '../components/TotpCodeModal';
import { isCloudDefaultsConfigured } from '../config/cloudDefaults';
import { firebaseClient } from '../services/firebaseClient';
import { firestoreService } from '../services/firestoreService';
import { preferencesService, type ThemePreference } from '../services/preferencesService';
import {
  getEffectiveVapidKey,
  getStoredWebFcmToken,
  isIosDevice,
  isStandalonePwa,
  setCustomVapidKey,
  webPushService,
} from '../services/webPushService';
import type { DeviceStatus, GlobalConfig } from '../types/models';
import { buildBackupJson, isLegacyWeakPinHash, validateNewParentPin } from '../utils/defaults';
import { parseFirebaseConfigInput } from '../utils/firebaseConfigParser';
import { formatFirebaseError } from '../utils/firebaseErrorFormatter';

interface SettingsScreenProps {
  globalConfig: GlobalConfig;
  devices?: DeviceStatus[];
  userEmail: string;
  onConnectionModeChanged: () => void;
  onSignedOut: () => void;
  onShowToast: (msg: string) => void;
}

type ProtectionToggleKey =
  | 'enforceSafeSearch'
  | 'enforceYoutubeRestrictedMode'
  | 'blockIncognito'
  | 'blockVpnAndProxy'
  | 'blockExtraBrowsers'
  | 'blockUntrustedDownloadsExe'
  | 'eyeCareEnabled'
  | 'autoUpdatePc'
  | 'experimentalAuditOnlyMode'
  | 'experimentalAgreementMode';

const PROTECTION_TOGGLES: ReadonlyArray<{
  key: ProtectionToggleKey;
  label: string;
  description: string;
}> = [
  {
    key: 'enforceSafeSearch',
    label: 'Ép tìm kiếm an toàn (SafeSearch — Google/Bing/DuckDuckGo)',
    description: 'Bắt buộc chế độ Tìm kiếm An toàn trên Google, Bing và DuckDuckGo ở cấp DNS.',
  },
  {
    key: 'enforceYoutubeRestrictedMode',
    label: 'Chế độ hạn chế YouTube',
    description: 'Lọc tự động các video nhạy cảm và bình luận không phù hợp trên YouTube.',
  },
  {
    key: 'blockIncognito',
    label: 'Chặn cửa sổ Ẩn danh',
    description: 'Tự động ngăn chế độ Incognito / InPrivate trên trình duyệt để tránh lách lọc.',
  },
  {
    key: 'blockVpnAndProxy',
    label: 'Chặn VPN & Proxy',
    description: 'Ngăn cài đặt hoặc bật VPN/Proxy vượt bộ lọc DNS KidGuard.',
  },
  {
    key: 'blockExtraBrowsers',
    label: 'Chặn trình duyệt lạ',
    description: 'Ngăn tải trình duyệt không được hỗ trợ để né bộ lọc web.',
  },
  {
    key: 'blockUntrustedDownloadsExe',
    label: 'Chặn chạy tệp .exe không tin cậy',
    description: 'Cảnh báo và chặn tệp thực thi .exe lạ vừa tải về trong thư mục Downloads.',
  },
  {
    key: 'eyeCareEnabled',
    label: 'Nhắc bảo vệ mắt định kỳ',
    description: 'Hiển thị nhắc nhở nghỉ ngơi bảo vệ thị lực cho con theo quy tắc 20-20-20.',
  },
  {
    key: 'autoUpdatePc',
    label: 'Tự động cập nhật KidGuard PC',
    description: 'Cho phép máy tính của con tự cập nhật bản vá bảo mật mới nhất.',
  },
];

const EXPERIMENTAL_TOGGLES: ReadonlyArray<{
  key: ProtectionToggleKey;
  label: string;
  description: string;
}> = [
  {
    key: 'experimentalAuditOnlyMode',
    label: 'Chế độ đồng hành mềm (Audit-only)',
    description: 'Chỉ ghi log bypass_events.jsonl cục bộ và gửi cảnh báo thay vì chặn cứng.',
  },
  {
    key: 'experimentalAgreementMode',
    label: 'Agreement Mode (Thỏa thuận với con)',
    description: 'Cho phép con xem quy định và gửi đề xuất điều chỉnh (chống spam 15 phút).',
  },
];

function formatTokenPreview(token: string): string {
  if (!token) return 'Chưa đăng ký trên trình duyệt này';
  if (token.length <= 24) return token;
  return `${token.slice(0, 14)}…${token.slice(-8)}`;
}

function getNotificationPermissionLabel(): {
  label: string;
  tone: 'emerald' | 'amber' | 'red';
} {
  if (typeof window === 'undefined' || !('Notification' in window)) {
    return { label: 'Chưa hỗ trợ', tone: 'amber' };
  }
  switch (Notification.permission) {
    case 'granted':
      return { label: 'Đã cấp quyền', tone: 'emerald' };
    case 'denied':
      return { label: 'Đang bị chặn', tone: 'red' };
    default:
      return { label: 'Chưa bật', tone: 'amber' };
  }
}

type SettingsSheetKey = 'account' | 'security' | 'limits' | 'system';

const SETTINGS_SHEETS: ReadonlyArray<{
  key: SettingsSheetKey;
  label: string;
  icon: ReactNode;
}> = [
  { key: 'account', label: 'Tài khoản', icon: <UserCheck className="h-5 w-5" /> },
  { key: 'security', label: 'Bảo mật', icon: <Lock className="h-5 w-5" /> },
  { key: 'limits', label: 'Dữ liệu', icon: <Save className="h-5 w-5" /> },
  { key: 'system', label: 'Hệ thống', icon: <Sliders className="h-5 w-5" /> },
];

export function SettingsScreen({
  globalConfig,
  devices = [],
  userEmail,
  onConnectionModeChanged,
  onSignedOut,
  onShowToast,
}: SettingsScreenProps) {
  const [activeSheet, setActiveSheet] = useState<SettingsSheetKey>('account');
  // 1. Role (preserves existing saved value such as legacy "Phụ huynh" without converting)
  const [parentRole, setParentRole] = useState<string>(() => preferencesService.getParentRole());
  const [roleSheetOpen, setRoleSheetOpen] = useState(false);
  const [customRoleMode, setCustomRoleMode] = useState(false);
  const [customRoleDraft, setCustomRoleDraft] = useState('');
  const [themeSheetOpen, setThemeSheetOpen] = useState(false);

  // 2. Theme & Web App PIN
  const [theme, setTheme] = useState<ThemePreference>(() => preferencesService.getTheme());
  const [appLockEnabled, setAppLockEnabled] = useState<boolean>(() =>
    preferencesService.isAppLockEnabled(),
  );
  const [hasAppLockPin, setHasAppLockPin] = useState<boolean>(() =>
    Boolean(preferencesService.getAppLockPinHash()),
  );
  const [appPinModalOpen, setAppPinModalOpen] = useState(false);
  const [appPinDraft, setAppPinDraft] = useState('');
  const [appPinConfirm, setAppPinConfirm] = useState('');
  const [savingAppPin, setSavingAppPin] = useState(false);

  // 3. Connection mode & Web Push
  const [switchModalOpen, setSwitchModalOpen] = useState(false);
  const [selfHostedJson, setSelfHostedJson] = useState('');
  const [switchingMode, setSwitchingMode] = useState(false);
  const [qrModalOpen, setQrModalOpen] = useState(false);
  const selfHostedFileInputRef = useRef<HTMLInputElement | null>(null);

  const [vapidDraft, setVapidDraft] = useState<string>(() =>
    firebaseClient.connectionMode === 'self_hosted' ? getEffectiveVapidKey() : '',
  );
  const [pushTokenPreview, setPushTokenPreview] = useState<string>(() =>
    getStoredWebFcmToken(),
  );
  const [syncingPush, setSyncingPush] = useState(false);
  const [pushMessage, setPushMessage] = useState<string | null>(null);

  // 4. Global default limits
  const [maxContinuous, setMaxContinuous] = useState<string>(
    String(globalConfig.maxContinuousMinutes),
  );
  const [resetBreak, setResetBreak] = useState<string>(String(globalConfig.resetBreakMinutes));
  const [weekdayQuota, setWeekdayQuota] = useState<string>(
    String(globalConfig.weekdayDailyQuotaMinutes),
  );
  const [weekendQuota, setWeekendQuota] = useState<string>(
    String(globalConfig.weekendDailyQuotaMinutes),
  );
  const [savingLimits, setSavingLimits] = useState(false);

  // 5. Protection toggles
  const [busyToggle, setBusyToggle] = useState<ProtectionToggleKey | null>(null);

  // 6. PC Parent PIN & One-Time TOTP
  const [pcPinNew, setPcPinNew] = useState('');
  const [pcPinConfirm, setPcPinConfirm] = useState('');
  const [savingPcPin, setSavingPcPin] = useState(false);
  const [busyTotpOnlyToggle, setBusyTotpOnlyToggle] = useState(false);

  // 7. Backup & Restore
  const [restoreJson, setRestoreJson] = useState('');
  const [restoringBackup, setRestoringBackup] = useState(false);
  const [confirmRestoreOpen, setConfirmRestoreOpen] = useState(false);
  const backupFileInputRef = useRef<HTMLInputElement | null>(null);

  // 8. Sign out
  const [confirmSignOutOpen, setConfirmSignOutOpen] = useState(false);
  const [signingOut, setSigningOut] = useState(false);

  useEffect(() => {
    setMaxContinuous(String(globalConfig.maxContinuousMinutes));
    setResetBreak(String(globalConfig.resetBreakMinutes));
    setWeekdayQuota(String(globalConfig.weekdayDailyQuotaMinutes));
    setWeekendQuota(String(globalConfig.weekendDailyQuotaMinutes));
  }, [
    globalConfig.maxContinuousMinutes,
    globalConfig.resetBreakMinutes,
    globalConfig.weekdayDailyQuotaMinutes,
    globalConfig.weekendDailyQuotaMinutes,
  ]);

  const connectionMode = firebaseClient.connectionMode;
  const activeProjectId = firebaseClient.activeConfig?.projectId || '';
  const savedSelfHosted = firebaseClient.loadSavedSelfHostedConfig();
  const notifStatus = getNotificationPermissionLabel();
  const needsIosInstall = isIosDevice() && !isStandalonePwa();

  useEffect(() => {
    setVapidDraft(connectionMode === 'self_hosted' ? getEffectiveVapidKey() : '');
  }, [connectionMode, activeProjectId]);

  const handleSaveRole = (roleValue: string) => {
    const saved = preferencesService.setParentRole(roleValue);
    setParentRole(saved);
    onShowToast(`Đã lưu vai trò thiết bị: ${saved}`);
  };

  const handleSelectTheme = (nextTheme: ThemePreference) => {
    preferencesService.setTheme(nextTheme);
    setTheme(nextTheme);
    const label =
      nextTheme === 'light' ? 'Sáng' : nextTheme === 'dark' ? 'Tối' : 'Theo hệ thống';
    onShowToast(`Đã chuyển giao diện sang ${label}.`);
  };

  const handleToggleAppLock = () => {
    if (appLockEnabled) {
      preferencesService.disableAppLock();
      setAppLockEnabled(false);
      onShowToast('Đã tắt khóa PIN Web App.');
      return;
    }

    if (preferencesService.enableAppLockIfConfigured()) {
      setAppLockEnabled(true);
      onShowToast('Đã bật khóa PIN 4 số cho Web App.');
    } else {
      setAppPinDraft('');
      setAppPinConfirm('');
      setAppPinModalOpen(true);
    }
  };

  const handleSaveAppLockPin = async (e: FormEvent) => {
    e.preventDefault();
    if (!/^\d{4}$/.test(appPinDraft.trim())) {
      onShowToast('Mã PIN khóa Web App phải gồm đúng 4 chữ số.');
      return;
    }
    if (appPinDraft.trim() !== appPinConfirm.trim()) {
      onShowToast('Mã PIN xác nhận không khớp.');
      return;
    }
    setSavingAppPin(true);
    try {
      await preferencesService.setAppLockPin(appPinDraft.trim());
      setAppLockEnabled(true);
      setHasAppLockPin(true);
      setAppPinModalOpen(false);
      setAppPinDraft('');
      setAppPinConfirm('');
      onShowToast('Đã lưu và bật khóa PIN 4 số cho Web App.');
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể lưu mã PIN khóa Web App.'));
    } finally {
      setSavingAppPin(false);
    }
  };

  const handleSwitchToCloud = async () => {
    setSwitchingMode(true);
    try {
      await webPushService.cleanupTokenOnSignOut();
      await firebaseClient.switchConnectionMode('cloud_shared');
      setSwitchModalOpen(false);
      onShowToast('Đã chuyển sang chế độ Cloud miễn phí. Vui lòng đăng nhập lại.');
      onConnectionModeChanged();
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể chuyển sang Cloud miễn phí.'));
    } finally {
      setSwitchingMode(false);
    }
  };

  const handleActivateSelfHostedRaw = async (rawJson: string) => {
    setSwitchingMode(true);
    try {
      const parsed = parseFirebaseConfigInput(rawJson);
      await webPushService.cleanupTokenOnSignOut();
      await firebaseClient.switchConnectionMode('self_hosted', parsed);
      setSwitchModalOpen(false);
      setSelfHostedJson('');
      onShowToast(
        `Đã kết nối dự án Firebase riêng (${parsed.projectId}). Vui lòng đăng nhập lại.`,
      );
      onConnectionModeChanged();
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Cấu hình Firebase riêng không hợp lệ.'));
    } finally {
      setSwitchingMode(false);
    }
  };

  const handleReuseSavedSelfHosted = async () => {
    if (!savedSelfHosted) return;
    setSwitchingMode(true);
    try {
      await webPushService.cleanupTokenOnSignOut();
      await firebaseClient.switchConnectionMode('self_hosted', savedSelfHosted);
      setSwitchModalOpen(false);
      onShowToast(
        `Đã chuyển sang Firebase riêng (${savedSelfHosted.projectId}). Vui lòng đăng nhập lại.`,
      );
      onConnectionModeChanged();
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể chuyển chế độ kết nối.'));
    } finally {
      setSwitchingMode(false);
    }
  };

  const handleSelfHostedFileChange = (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    const reader = new FileReader();
    reader.onload = () => {
      const text = typeof reader.result === 'string' ? reader.result : '';
      setSelfHostedJson(text);
      onShowToast(`Đã đọc tệp "${file.name}". Bấm "Áp dụng cấu hình" để kích hoạt.`);
    };
    reader.onerror = () => {
      onShowToast('Không thể đọc tệp JSON đã chọn.');
    };
    reader.readAsText(file);
  };

  const handleQrScanned = (decodedText: string) => {
    setQrModalOpen(false);
    setSelfHostedJson(decodedText);
    void handleActivateSelfHostedRaw(decodedText);
  };

  const handleSaveVapidKey = () => {
    setCustomVapidKey(vapidDraft);
    onShowToast(
      vapidDraft.trim() ? 'Đã lưu VAPID Key tùy chỉnh.' : 'Đã xóa VAPID Key tùy chỉnh.',
    );
  };

  const handleEnableWebPush = async () => {
    setSyncingPush(true);
    setPushMessage(null);
    try {
      if (connectionMode === 'self_hosted' && vapidDraft.trim()) {
        setCustomVapidKey(vapidDraft);
      }
      const res = await webPushService.enableAndSyncPush();
      if (res.ok && res.token) {
        setPushTokenPreview(res.token);
        setPushMessage('Đã bật và đồng bộ thông báo đẩy thành công trên thiết bị này.');
        onShowToast('Đã bật thông báo đẩy Web Push thành công!');
      } else {
        const msg = res.reason || 'Không thể bật thông báo đẩy.';
        setPushMessage(msg);
        onShowToast(msg);
      }
    } catch (err) {
      const msg = formatFirebaseError(err, 'Lỗi khi đăng ký Web Push.');
      setPushMessage(msg);
      onShowToast(msg);
    } finally {
      setSyncingPush(false);
    }
  };

  const handleSaveLimits = async (e: FormEvent) => {
    e.preventDefault();
    const maxContVal = Number(maxContinuous);
    const resetVal = Number(resetBreak);
    const weekdayVal = Number(weekdayQuota);
    const weekendVal = Number(weekendQuota);

    if (
      !Number.isFinite(maxContVal) ||
      maxContVal < 1 ||
      !Number.isFinite(resetVal) ||
      resetVal < 1 ||
      !Number.isFinite(weekdayVal) ||
      weekdayVal < 0 ||
      !Number.isFinite(weekendVal) ||
      weekendVal < 0
    ) {
      onShowToast('Vui lòng nhập số phút hợp lệ.');
      return;
    }

    setSavingLimits(true);
    try {
      await firestoreService.updateGlobalLimits({
        maxContinuousMinutes: maxContVal,
        resetBreakMinutes: resetVal,
        weekdayDailyQuotaMinutes: weekdayVal,
        weekendDailyQuotaMinutes: weekendVal,
      });
      onShowToast('Đã lưu giới hạn mặc định toàn gia đình.');
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể lưu giới hạn mặc định.'));
    } finally {
      setSavingLimits(false);
    }
  };

  const handleToggleProtection = async (key: ProtectionToggleKey) => {
    const currentValue = globalConfig[key];
    setBusyToggle(key);
    try {
      await firestoreService.updateProtectionToggles({ [key]: !currentValue });
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể cập nhật thiết lập bảo vệ.'));
    } finally {
      setBusyToggle(null);
    }
  };

  const handleToggleRequireOneTimeCode = async () => {
    const nextValue = !globalConfig.requireOneTimeCodeOnPc;
    setBusyTotpOnlyToggle(true);
    try {
      await firestoreService.updateRequireOneTimeCodeOnPc(nextValue);
      onShowToast(
        nextValue
          ? 'Đã bật chế độ chỉ dùng mã 1 lần trên PC (tắt PIN tĩnh).'
          : 'Đã cho phép dùng lại cả mã PIN tĩnh và mã 1 lần trên PC.',
      );
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể cập nhật tùy chọn mã 1 lần.'));
    } finally {
      setBusyTotpOnlyToggle(false);
    }
  };

  const handleUpdatePcPin = async (e: FormEvent) => {
    e.preventDefault();
    const trimmed = pcPinNew.trim();
    const validationError = validateNewParentPin(trimmed);
    if (validationError) {
      onShowToast(validationError);
      return;
    }
    if (trimmed !== pcPinConfirm.trim()) {
      onShowToast('Xác nhận mã PIN PC không khớp.');
      return;
    }
    setSavingPcPin(true);
    try {
      await firestoreService.updateParentPin(trimmed);
      setPcPinNew('');
      setPcPinConfirm('');
      onShowToast('Đã đổi mã PIN phụ huynh trên PC thành công.');
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể cập nhật mã PIN PC.'));
    } finally {
      setSavingPcPin(false);
    }
  };

  const handleDownloadBackup = () => {
    const now = new Date();
    const y = now.getFullYear();
    const m = String(now.getMonth() + 1).padStart(2, '0');
    const d = String(now.getDate()).padStart(2, '0');
    const filename = `kidguard_backup_${y}${m}${d}.json`;

    const jsonText = JSON.stringify(buildBackupJson(globalConfig), null, 2);
    const blob = new Blob([jsonText], { type: 'application/json;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = filename;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
    onShowToast(`Đã tải xuống tệp sao lưu ${filename}.`);
  };

  const handleCopyBackup = async () => {
    const jsonText = JSON.stringify(buildBackupJson(globalConfig), null, 2);
    try {
      await navigator.clipboard.writeText(jsonText);
      onShowToast('Đã sao chép JSON cấu hình vào bộ nhớ tạm.');
    } catch {
      onShowToast('Trình duyệt không cho phép sao chép tự động. Hãy tải tệp sao lưu (.json).');
    }
  };

  const handleBackupFileChange = (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    const reader = new FileReader();
    reader.onload = () => {
      const text = typeof reader.result === 'string' ? reader.result : '';
      setRestoreJson(text);
      onShowToast(`Đã nạp nội dung tệp "${file.name}". Bấm "Khôi phục cấu hình" để áp dụng.`);
    };
    reader.onerror = () => {
      onShowToast('Không thể đọc tệp sao lưu đã chọn.');
    };
    reader.readAsText(file);
  };

  const handleConfirmRestoreBackup = async () => {
    setRestoringBackup(true);
    try {
      await firestoreService.restoreGlobalConfigBackup(restoreJson);
      setRestoreJson('');
      setConfirmRestoreOpen(false);
      onShowToast('Đã khôi phục cấu hình KidGuard thành công!');
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể khôi phục cấu hình từ JSON.'));
    } finally {
      setRestoringBackup(false);
    }
  };

  const handleConfirmSignOut = async () => {
    setSigningOut(true);
    try {
      await webPushService.cleanupTokenOnSignOut();
      if (firebaseClient.auth) {
        await signOut(firebaseClient.auth);
      }
      setConfirmSignOutOpen(false);
      onSignedOut();
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể đăng xuất. Vui lòng thử lại.'));
    } finally {
      setSigningOut(false);
    }
  };

  return (
    <div className="min-h-screen bg-kg-lightBg pb-28 text-slate-900 dark:bg-kg-darkBg dark:text-slate-100">
      {/* Compact Top Header (no duplicate version badge here) */}
      <header className="sticky top-0 z-30 border-b border-kg-lightBorder bg-white/95 backdrop-blur-md pt-safe dark:border-kg-darkBorder dark:bg-kg-darkSurface/95">
        <div className="mx-auto max-w-2xl px-4 py-3">
          <h1 className="text-xl font-bold tracking-tight">Cài đặt</h1>
        </div>
      </header>

      <main className="mx-auto max-w-2xl space-y-4 px-4 pt-4">
        {/* Fixed 4-tab bar (auto-switches to 2x2 on narrow widths or large font scale) */}
        <AdaptiveFourTabBar
          items={SETTINGS_SHEETS}
          selectedKey={activeSheet}
          onSelect={(key) => setActiveSheet(key)}
        />

        <div key={activeSheet} className="kg-tab-enter space-y-4">
        {/* Sheet: Tài khoản — Compact One UI list */}
        {activeSheet === 'account' && (
        <>
          <SettingsGroup>
            <SettingsRow
              icon={<UserCheck className="h-5 w-5" />}
              title="Tài khoản"
              subtitle={userEmail || 'Chưa có email'}
              showChevron={false}
            />
            <SettingsRow
              icon={<ShieldCheck className="h-5 w-5" />}
              title="Tên hiển thị"
              value={parentRole}
              onClick={() => {
                setCustomRoleMode(false);
                setCustomRoleDraft(parentRole);
                setRoleSheetOpen(true);
              }}
            />
            <SettingsRow
              icon={
                theme === 'dark' ? (
                  <Moon className="h-5 w-5" />
                ) : theme === 'light' ? (
                  <Sun className="h-5 w-5" />
                ) : (
                  <Monitor className="h-5 w-5" />
                )
              }
              title="Giao diện"
              value={
                theme === 'dark'
                  ? 'Tối'
                  : theme === 'light'
                    ? 'Sáng'
                    : 'Theo hệ thống'
              }
              onClick={() => setThemeSheetOpen(true)}
            />
          </SettingsGroup>

          <SettingsGroup>
            <SettingsRow
              icon={<LogOut className="h-5 w-5 text-red-600 dark:text-red-400" />}
              title="Đăng xuất"
              titleClassName="text-red-600 dark:text-red-400"
              onClick={() => setConfirmSignOutOpen(true)}
            />
          </SettingsGroup>

          <SelectionSheet
            open={roleSheetOpen}
            title="Tên hiển thị"
            subtitle="Dùng cho thông báo và nhật ký trên thiết bị này"
            options={[
              { value: 'Bố', label: 'Bố' },
              { value: 'Mẹ', label: 'Mẹ' },
              { value: 'Ông', label: 'Ông' },
              { value: 'Bà', label: 'Bà' },
              { value: '__custom__', label: 'Tùy chỉnh...' },
            ]}
            value={
              (['Bố', 'Mẹ', 'Ông', 'Bà'] as const).includes(parentRole as 'Bố' | 'Mẹ' | 'Ông' | 'Bà')
                ? parentRole
                : '__custom__'
            }
            onSelect={(val) => {
              if (val === '__custom__') {
                setCustomRoleDraft(parentRole);
                setCustomRoleMode(true);
                return;
              }
              handleSaveRole(val);
              setRoleSheetOpen(false);
              setCustomRoleMode(false);
            }}
            onClose={() => {
              setRoleSheetOpen(false);
              setCustomRoleMode(false);
            }}
            footer={
              customRoleMode ? (
                <form
                  onSubmit={(e) => {
                    e.preventDefault();
                    const trimmed = customRoleDraft.trim();
                    if (!trimmed) {
                      onShowToast('Tên hiển thị không được để trống.');
                      return;
                    }
                    handleSaveRole(trimmed.slice(0, 32));
                    setRoleSheetOpen(false);
                    setCustomRoleMode(false);
                  }}
                  className="space-y-3 rounded-2xl border border-kg-lightBorder bg-white p-3.5 dark:border-kg-darkBorder dark:bg-kg-darkSurface"
                >
                  <input
                    type="text"
                    maxLength={32}
                    value={customRoleDraft}
                    onChange={(e) => setCustomRoleDraft(e.target.value)}
                    placeholder="VD: Ông nội, Cô giáo..."
                    autoFocus
                    className="w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2.5 text-base text-slate-900 focus:border-kg-accent focus:outline-none dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100"
                  />
                  <div className="flex justify-end gap-2">
                    <button
                      type="button"
                      onClick={() => setCustomRoleMode(false)}
                      className="rounded-xl px-4 py-2 text-sm font-semibold text-slate-600 hover:bg-slate-100 dark:text-slate-300 dark:hover:bg-slate-800"
                    >
                      Hủy
                    </button>
                    <button
                      type="submit"
                      className="rounded-xl bg-kg-accent px-4 py-2 text-sm font-semibold text-white dark:bg-kg-accentDark"
                    >
                      Lưu
                    </button>
                  </div>
                </form>
              ) : undefined
            }
          />

          <SelectionSheet
            open={themeSheetOpen}
            title="Giao diện"
            options={[
              { value: 'light', label: 'Sáng' },
              { value: 'dark', label: 'Tối' },
              { value: 'system', label: 'Theo hệ thống' },
            ]}
            value={theme}
            onSelect={(next) => {
              handleSelectTheme(next as ThemePreference);
              setThemeSheetOpen(false);
            }}
            onClose={() => setThemeSheetOpen(false)}
          />
          <CompactSectionHeader title="Phiên đăng nhập cục bộ" />
        </>
        )}

        {/* Sheet: Bảo mật — Web App PIN Lock */}
        {activeSheet === 'security' && (
        <details className="group rounded-2xl border border-kg-lightBorder bg-white p-4 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
          <summary className="flex cursor-pointer list-none items-center justify-between gap-2.5 group-open:mb-3">
            <div className="flex items-center gap-2.5">
              <Lock className="h-5 w-5 text-kg-accent dark:text-kg-accentDark" />
              <div>
                <h2 className="text-sm font-bold sm:text-base">Khóa Web App bằng mã PIN 4 số</h2>
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  Yêu cầu nhập PIN khi mở lại ứng dụng hoặc ẩn quá 60 giây
                </p>
              </div>
            </div>
            <span className="shrink-0 text-slate-400 transition-transform group-open:rotate-180">▾</span>
          </summary>

          <div className="flex items-center justify-between gap-3 rounded-xl border border-kg-lightBorder bg-kg-lightSubtle/60 p-3 dark:border-kg-darkBorder dark:bg-kg-darkSubtle/50">
            <div className="min-w-0">
              <p className="text-sm font-semibold">Khóa Web App bằng mã PIN 4 số</p>
              <p className="text-xs text-slate-500 dark:text-slate-400">
                Yêu cầu nhập PIN khi mở lại ứng dụng hoặc ẩn quá 60 giây
              </p>
            </div>
            <button
              type="button"
              role="switch"
              aria-checked={appLockEnabled}
              onClick={handleToggleAppLock}
              className={`relative inline-flex h-7 w-12 shrink-0 items-center rounded-full transition ${
                appLockEnabled
                  ? 'bg-kg-accent dark:bg-kg-accentDark'
                  : 'bg-slate-300 dark:bg-slate-600'
              }`}
            >
              <span
                className={`inline-block h-5 w-5 transform rounded-full bg-white shadow transition ${
                  appLockEnabled ? 'translate-x-6' : 'translate-x-1'
                }`}
              />
            </button>
          </div>

          <div className="mt-3 flex justify-end">
            <button
              type="button"
              onClick={() => {
                setAppPinDraft('');
                setAppPinConfirm('');
                setAppPinModalOpen(true);
              }}
              className="inline-flex items-center gap-1.5 rounded-xl border border-kg-lightBorder bg-white px-3 py-2 text-xs font-semibold text-slate-700 transition hover:bg-kg-lightSubtle dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-200 dark:hover:bg-kg-darkSubtle"
            >
              <KeyRound className="h-3.5 w-3.5" />
              <span>{hasAppLockPin ? 'Đổi mã PIN 4 số Web App' : 'Thiết lập mã PIN 4 số'}</span>
            </button>
          </div>
        </details>
        )}

        {/* Sheet: Hệ thống — Connection Mode & Web Push */}
        {activeSheet === 'system' && (
        <details open className="group space-y-4 rounded-2xl border border-kg-lightBorder bg-white p-4 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
          <summary className="flex cursor-pointer list-none items-center justify-between gap-2.5">
            <div className="flex items-center gap-2.5">
              {connectionMode === 'cloud_shared' ? (
                <Cloud className="h-5 w-5 text-kg-accent dark:text-kg-accentDark" />
              ) : (
                <Server className="h-5 w-5 text-emerald-500" />
              )}
              <div>
                <h2 className="text-sm font-bold sm:text-base">
                  Chế độ kết nối & Thông báo đẩy Web Push
                </h2>
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  Quản lý máy chủ Firebase và cảnh báo tức thời về điện thoại
                </p>
              </div>
            </div>
            <span className="shrink-0 text-slate-400 transition-transform group-open:rotate-180">▾</span>
          </summary>

          {/* Connection Mode Card */}
          <div className="rounded-xl border border-kg-lightBorder bg-kg-lightSubtle/60 p-3.5 dark:border-kg-darkBorder dark:bg-kg-darkSubtle/50">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="min-w-0">
                <p className="text-xs font-semibold uppercase tracking-wide text-slate-500 dark:text-slate-400">
                  Chế độ hiện tại
                </p>
                <p className="mt-0.5 text-sm font-bold">
                  {connectionMode === 'cloud_shared'
                    ? 'Cloud miễn phí (0 file JSON)'
                    : `Tự chủ Firebase riêng (${activeProjectId || 'Chưa rõ'})`}
                </p>
                {activeProjectId && (
                  <p className="mt-0.5 text-xs text-slate-500 dark:text-slate-400">
                    Project ID: <span className="font-mono">{activeProjectId}</span>
                  </p>
                )}
              </div>
              <button
                type="button"
                onClick={() => setSwitchModalOpen(true)}
                className="inline-flex items-center gap-1.5 rounded-xl bg-white px-3 py-2 text-xs font-semibold text-kg-accent shadow-sm ring-1 ring-kg-lightBorder transition hover:bg-indigo-50 dark:bg-kg-darkBg dark:text-kg-accentDark dark:ring-kg-darkBorder dark:hover:bg-indigo-950/40"
              >
                <RefreshCw className="h-3.5 w-3.5" />
                <span>Chuyển chế độ</span>
              </button>
            </div>
          </div>

          {/* Web Push Card */}
          <div className="space-y-3 rounded-xl border border-kg-lightBorder bg-kg-lightSubtle/40 p-3.5 dark:border-kg-darkBorder dark:bg-kg-darkSubtle/30">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex items-center gap-2">
                <BellRing className="h-4 w-4 text-kg-accent dark:text-kg-accentDark" />
                <span className="text-sm font-bold">Trạng thái Thông báo đẩy</span>
              </div>
              <span
                className={`rounded-full px-2.5 py-0.5 text-xs font-semibold ${
                  notifStatus.tone === 'emerald'
                    ? 'bg-emerald-100 text-emerald-700 dark:bg-emerald-950/50 dark:text-emerald-300'
                    : notifStatus.tone === 'red'
                      ? 'bg-red-100 text-red-700 dark:bg-red-950/50 dark:text-red-300'
                      : 'bg-amber-100 text-amber-800 dark:bg-amber-950/50 dark:text-amber-300'
                }`}
              >
                {notifStatus.label}
              </span>
            </div>

            <div className="grid grid-cols-1 gap-2 text-xs sm:grid-cols-2">
              <div className="rounded-lg bg-white p-2.5 dark:bg-kg-darkBg">
                <p className="text-slate-500 dark:text-slate-400">Token thiết bị này</p>
                <p className="mt-0.5 truncate font-mono font-medium text-slate-800 dark:text-slate-200">
                  {formatTokenPreview(pushTokenPreview)}
                </p>
              </div>
              <div className="rounded-lg bg-white p-2.5 dark:bg-kg-darkBg">
                <p className="text-slate-500 dark:text-slate-400">Tổng thiết bị phụ huynh nhận tin</p>
                <p className="mt-0.5 font-bold text-slate-800 tabular-nums dark:text-slate-200">
                  {globalConfig.parentFcmTokens.length} thiết bị đã đồng bộ
                </p>
              </div>
            </div>

            {needsIosInstall && (
              <div className="rounded-xl border border-amber-200 bg-amber-50 p-3 text-xs text-amber-900 dark:border-amber-500/30 dark:bg-amber-950/30 dark:text-amber-200">
                Trên iPhone/iPad, hãy mở KidGuard bằng Safari → bấm <strong>Chia sẻ (Share)</strong>{' '}
                → <strong>Thêm vào Màn hình chính</strong>, sau đó mở từ biểu tượng ngoài màn hình
                chính để nhận thông báo đẩy iOS 16.4+.
              </div>
            )}

            {connectionMode === 'cloud_shared' ? (
              <div className="rounded-xl border border-emerald-200/80 bg-emerald-50/70 p-3 text-xs text-emerald-800 dark:border-emerald-500/30 dark:bg-emerald-950/30 dark:text-emerald-200">
                Chế độ <strong>Cloud gia đình</strong> đã tích hợp sẵn Web Push (VAPID Key). Bạn chỉ
                cần ghim ra Màn hình chính (trên iPhone) rồi bấm nút bên dưới để bật chuông báo.
              </div>
            ) : (
              <div className="space-y-1.5">
                <label className="block text-xs font-medium text-slate-600 dark:text-slate-300">
                  VAPID Key (Web Push Certificate cho Firebase riêng)
                </label>
                <div className="flex items-center gap-2">
                  <input
                    type="text"
                    value={vapidDraft}
                    onChange={(e) => setVapidDraft(e.target.value)}
                    placeholder="Dán Public VAPID Key từ Firebase Console..."
                    className="min-w-0 flex-1 rounded-xl border border-kg-lightBorder bg-white px-3 py-2 text-base text-slate-900 placeholder:text-slate-400 focus:border-kg-accent focus:outline-none focus:ring-2 focus:ring-kg-accent/20 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100 dark:focus:border-kg-accentDark"
                  />
                  <button
                    type="button"
                    onClick={handleSaveVapidKey}
                    className="shrink-0 rounded-xl border border-kg-lightBorder bg-white px-3 py-2.5 text-xs font-semibold text-slate-700 hover:bg-kg-lightSubtle dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-200 dark:hover:bg-kg-darkSubtle"
                  >
                    Lưu Key
                  </button>
                </div>
                <p className="text-[11px] leading-relaxed text-slate-500 dark:text-slate-400">
                  Chế độ Tự chủ cần tạo thêm <strong>Web App</strong> +{' '}
                  <strong>Web Push certificate (VAPID Key)</strong> trong Firebase Console riêng và
                  thêm tên miền Web App vào <strong>Authorized domains</strong> để iPhone nhận chuông
                  đẩy.
                </p>
              </div>
            )}

            {pushMessage && (
              <p className="rounded-xl bg-white px-3 py-2 text-xs text-slate-700 dark:bg-kg-darkBg dark:text-slate-300">
                {pushMessage}
              </p>
            )}

            <button
              type="button"
              disabled={syncingPush}
              onClick={handleEnableWebPush}
              className="flex w-full items-center justify-center gap-2 rounded-xl bg-kg-accent px-4 py-2.5 text-sm font-semibold text-white shadow-sm transition hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark dark:hover:bg-indigo-500"
            >
              {syncingPush ? (
                <Loader2 className="h-4 w-4 animate-spin" />
              ) : (
                <Bell className="h-4 w-4" />
              )}
              <span>Bật / Đồng bộ lại thông báo đẩy</span>
            </button>
          </div>
        </details>
        )}

        {/* Sheet: Hạn mức & Sao lưu — Family Default Limits */}
        {activeSheet === 'limits' && (
        <details open className="group rounded-2xl border border-kg-lightBorder bg-white p-4 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
          <summary className="flex cursor-pointer list-none items-center justify-between gap-2.5 group-open:mb-3">
            <div className="flex items-center gap-2.5">
              <Sliders className="h-5 w-5 text-kg-accent dark:text-kg-accentDark" />
              <div>
                <h2 className="text-sm font-bold sm:text-base">Giới hạn mặc định toàn gia đình</h2>
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  Áp dụng cho mọi máy tính không đặt giới hạn riêng
                </p>
              </div>
            </div>
            <span className="shrink-0 text-slate-400 transition-transform group-open:rotate-180">▾</span>
          </summary>

          <form onSubmit={handleSaveLimits} className="space-y-3">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <label className="block space-y-1">
                <span className="text-xs font-semibold text-slate-600 dark:text-slate-300">
                  Chơi liên tục tối đa (phút)
                </span>
                <input
                  type="number"
                  inputMode="numeric"
                  min={1}
                  max={1440}
                  value={maxContinuous}
                  onChange={(e) => setMaxContinuous(e.target.value)}
                  className="w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2 text-base font-semibold tabular-nums text-slate-900 focus:border-kg-accent focus:outline-none focus:ring-2 focus:ring-kg-accent/20 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100 dark:focus:border-kg-accentDark"
                />
              </label>

              <label className="block space-y-1">
                <span className="text-xs font-semibold text-slate-600 dark:text-slate-300">
                  Thời gian nghỉ đặt lại (phút)
                </span>
                <input
                  type="number"
                  inputMode="numeric"
                  min={1}
                  max={1440}
                  value={resetBreak}
                  onChange={(e) => setResetBreak(e.target.value)}
                  className="w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2 text-base font-semibold tabular-nums text-slate-900 focus:border-kg-accent focus:outline-none focus:ring-2 focus:ring-kg-accent/20 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100 dark:focus:border-kg-accentDark"
                />
              </label>

              <label className="block space-y-1">
                <span className="text-xs font-semibold text-slate-600 dark:text-slate-300">
                  Hạn mức ngày thường T2–T6 (phút)
                </span>
                <input
                  type="number"
                  inputMode="numeric"
                  min={0}
                  max={1440}
                  value={weekdayQuota}
                  onChange={(e) => setWeekdayQuota(e.target.value)}
                  className="w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2 text-base font-semibold tabular-nums text-slate-900 focus:border-kg-accent focus:outline-none focus:ring-2 focus:ring-kg-accent/20 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100 dark:focus:border-kg-accentDark"
                />
              </label>

              <label className="block space-y-1">
                <span className="text-xs font-semibold text-slate-600 dark:text-slate-300">
                  Hạn mức cuối tuần T7–CN (phút)
                </span>
                <input
                  type="number"
                  inputMode="numeric"
                  min={0}
                  max={1440}
                  value={weekendQuota}
                  onChange={(e) => setWeekendQuota(e.target.value)}
                  className="w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2 text-base font-semibold tabular-nums text-slate-900 focus:border-kg-accent focus:outline-none focus:ring-2 focus:ring-kg-accent/20 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100 dark:focus:border-kg-accentDark"
                />
              </label>
            </div>

            <button
              type="submit"
              disabled={savingLimits}
              className="flex w-full items-center justify-center gap-2 rounded-xl bg-kg-accent px-4 py-2.5 text-sm font-semibold text-white shadow-sm transition hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark dark:hover:bg-indigo-500"
            >
              {savingLimits ? (
                <Loader2 className="h-4 w-4 animate-spin" />
              ) : (
                <Save className="h-4 w-4" />
              )}
              <span>Lưu giới hạn mặc định</span>
            </button>
          </form>
        </details>
        )}

        {/* Sheet: Bảo mật — Advanced Protection Toggles */}
        {activeSheet === 'security' && (
        <>
        {/* 5. Advanced Protection Toggles */}
        <details className="group rounded-2xl border border-kg-lightBorder bg-white p-4 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
          <summary className="flex cursor-pointer list-none items-center justify-between gap-2.5 group-open:mb-3">
            <div className="flex items-center gap-2.5">
              <ShieldCheck className="h-5 w-5 text-emerald-500" />
              <div>
                <h2 className="text-sm font-bold sm:text-base">Bảo vệ nâng cao</h2>
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  Tự động đồng bộ ngay tới tất cả PC của con trong gia đình
                </p>
              </div>
            </div>
            <span className="shrink-0 text-slate-400 transition-transform group-open:rotate-180">▾</span>
          </summary>

          <div className="divide-y divide-kg-lightBorder dark:divide-kg-darkBorder">
            {PROTECTION_TOGGLES.map((item) => {
              const enabled = Boolean(globalConfig[item.key]);
              const isBusy = busyToggle === item.key;
              return (
                <div
                  key={item.key}
                  className="flex items-center justify-between gap-3 py-3 first:pt-1 last:pb-0"
                >
                  <div className="min-w-0">
                    <p className="text-sm font-semibold">{item.label}</p>
                    <p className="text-xs text-slate-500 dark:text-slate-400">{item.description}</p>
                  </div>
                  <button
                    type="button"
                    role="switch"
                    aria-checked={enabled}
                    disabled={isBusy}
                    onClick={() => handleToggleProtection(item.key)}
                    className={`relative inline-flex h-7 w-12 shrink-0 items-center rounded-full transition disabled:opacity-60 ${
                      enabled
                        ? 'bg-emerald-500'
                        : 'bg-slate-300 dark:bg-slate-600'
                    }`}
                  >
                    <span
                      className={`inline-block h-5 w-5 transform rounded-full bg-white shadow transition ${
                        enabled ? 'translate-x-6' : 'translate-x-1'
                      }`}
                    />
                  </button>
                </div>
              );
            })}
          </div>
        </details>

        {/* 5.2. Experimental Features (Default Off — Phase C1 & C2) */}
        <details className="group rounded-2xl border border-kg-lightBorder bg-white p-4 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
          <summary className="flex cursor-pointer list-none items-center justify-between gap-2.5 group-open:mb-3">
            <div>
              <h2 className="text-sm font-bold sm:text-base">
                Tính năng thử nghiệm (Mặc định tắt)
              </h2>
              <p className="text-xs text-slate-500 dark:text-slate-400">
                Dành cho gia đình có con lớn muốn đồng hành mềm hoặc thỏa thuận quy định
              </p>
            </div>
            <span className="shrink-0 text-slate-400 transition-transform group-open:rotate-180">▾</span>
          </summary>
          <div className="divide-y divide-kg-lightBorder dark:divide-kg-darkBorder">
            {EXPERIMENTAL_TOGGLES.map((item) => {
              const enabled = Boolean(globalConfig[item.key]);
              const isBusy = busyToggle === item.key;
              return (
                <div
                  key={item.key}
                  className="flex items-center justify-between gap-3 py-3 first:pt-1 last:pb-0"
                >
                  <div className="min-w-0">
                    <p className="text-sm font-semibold">{item.label}</p>
                    <p className="text-xs text-slate-500 dark:text-slate-400">{item.description}</p>
                  </div>
                  <button
                    type="button"
                    role="switch"
                    aria-checked={enabled}
                    disabled={isBusy}
                    onClick={() => handleToggleProtection(item.key)}
                    className={`relative inline-flex h-7 w-12 shrink-0 items-center rounded-full transition disabled:opacity-60 ${
                      enabled
                        ? 'bg-emerald-500'
                        : 'bg-slate-300 dark:bg-slate-600'
                    }`}
                  >
                    <span
                      className={`inline-block h-5 w-5 transform rounded-full bg-white shadow transition ${
                        enabled ? 'translate-x-6' : 'translate-x-1'
                      }`}
                    />
                  </button>
                </div>
              );
            })}
          </div>
        </details>

        {/* 5.5. One-Time Access Code (Anti-Shoulder-Surfing TOTP) */}
        <details className="group space-y-3.5 rounded-2xl border border-kg-lightBorder bg-white p-4 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
          <summary className="flex cursor-pointer list-none items-center justify-between gap-2.5">
            <div className="flex items-center gap-2.5">
              <KeyRound className="h-5 w-5 text-kg-accent dark:text-kg-accentDark" />
              <div>
                <h2 className="text-sm font-bold sm:text-base">
                  Mã truy cập 1 lần (Chống nhìn trộm PIN)
                </h2>
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  Mã 6 số đổi tự động mỗi 15 phút, dùng mở khóa PC ngay cả khi ngoại tuyến
                </p>
              </div>
            </div>
            <span className="shrink-0 text-slate-400 transition-transform group-open:rotate-180">▾</span>
          </summary>

          <TotpCodeDisplay
            secretFromConfig={globalConfig.parentTotpSecret}
            onShowToast={onShowToast}
            compact
          />

          <div className="flex items-center justify-between gap-3 rounded-xl border border-kg-lightBorder bg-kg-lightSubtle/60 p-3 dark:border-kg-darkBorder dark:bg-kg-darkSubtle/50">
            <div className="min-w-0">
              <p className="text-sm font-semibold">
                Chỉ dùng mã 1 lần trên PC (Tắt PIN tĩnh)
              </p>
              <p className="text-xs text-slate-500 dark:text-slate-400">
                Khi bật, PC chỉ chấp nhận mã 6 số tạm thời ở trên, vô hiệu hóa mã PIN cố định
              </p>
            </div>
            <button
              type="button"
              role="switch"
              aria-checked={globalConfig.requireOneTimeCodeOnPc}
              disabled={busyTotpOnlyToggle}
              onClick={() => void handleToggleRequireOneTimeCode()}
              className={`relative inline-flex h-7 w-12 shrink-0 items-center rounded-full transition disabled:opacity-60 ${
                globalConfig.requireOneTimeCodeOnPc
                  ? 'bg-kg-accent dark:bg-kg-accentDark'
                  : 'bg-slate-300 dark:bg-slate-600'
              }`}
            >
              <span
                className={`inline-block h-5 w-5 transform rounded-full bg-white shadow transition ${
                  globalConfig.requireOneTimeCodeOnPc ? 'translate-x-6' : 'translate-x-1'
                }`}
              />
            </button>
          </div>
        </details>

        {/* 6. Change PC Parent PIN */}
        <details className="group rounded-2xl border border-kg-lightBorder bg-white p-4 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
          <summary className="flex cursor-pointer list-none items-center justify-between gap-2.5 group-open:mb-3">
            <div className="flex items-center gap-2.5">
              <KeyRound className="h-5 w-5 text-amber-500" />
              <div>
                <h2 className="text-sm font-bold sm:text-base">Đổi mã PIN phụ huynh trên PC</h2>
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  Dùng để mở khóa cài đặt hoặc thoát tạm KidGuard trực tiếp trên máy tính Windows
                </p>
              </div>
            </div>
            <span className="shrink-0 text-slate-400 transition-transform group-open:rotate-180">▾</span>
          </summary>

          <form onSubmit={handleUpdatePcPin} className="space-y-3">
            {!globalConfig.requireOneTimeCodeOnPc &&
              (!globalConfig.parentPinHash || isLegacyWeakPinHash(globalConfig.parentPinHash)) && (
                <div className="rounded-xl border border-amber-300 bg-amber-50 px-3 py-2 text-xs text-amber-800 dark:border-amber-500/40 dark:bg-amber-500/10 dark:text-amber-200">
                  Mã PIN phụ huynh đang trống hoặc dùng mã mặc định dễ đoán. Vui lòng đặt mã PIN riêng (4–6 số) hoặc bật <strong>Chỉ dùng mã 1 lần TOTP 6 số</strong> để bảo mật tốt hơn.
                </div>
              )}
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <input
                type="password"
                autoComplete="new-password"
                value={pcPinNew}
                onChange={(e) => setPcPinNew(e.target.value)}
                placeholder="Mã PIN mới (tối thiểu 4 ký tự)"
                className="w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2 text-base text-slate-900 placeholder:text-slate-400 focus:border-kg-accent focus:outline-none focus:ring-2 focus:ring-kg-accent/20 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100 dark:focus:border-kg-accentDark"
              />
              <input
                type="password"
                autoComplete="new-password"
                value={pcPinConfirm}
                onChange={(e) => setPcPinConfirm(e.target.value)}
                placeholder="Nhập lại mã PIN mới"
                className="w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2 text-base text-slate-900 placeholder:text-slate-400 focus:border-kg-accent focus:outline-none focus:ring-2 focus:ring-kg-accent/20 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100 dark:focus:border-kg-accentDark"
              />
            </div>
            <button
              type="submit"
              disabled={savingPcPin}
              className="flex w-full items-center justify-center gap-2 rounded-xl bg-slate-900 px-4 py-2.5 text-sm font-semibold text-white transition hover:bg-slate-800 disabled:opacity-50 dark:bg-slate-100 dark:text-slate-900 dark:hover:bg-white"
            >
              {savingPcPin ? (
                <Loader2 className="h-4 w-4 animate-spin" />
              ) : (
                <KeyRound className="h-4 w-4" />
              )}
              <span>Cập nhật mã PIN PC</span>
            </button>
          </form>
        </details>
        </>
        )}

        {/* Sheet: Hạn mức & Sao lưu — Backup & Restore (.json) */}
        {activeSheet === 'limits' && (
        <details className="group space-y-3 rounded-2xl border border-kg-lightBorder bg-white p-4 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
          <summary className="flex cursor-pointer list-none items-center justify-between gap-2.5">
            <div className="flex items-center gap-2.5">
              <FileJson className="h-5 w-5 text-kg-accent dark:text-kg-accentDark" />
              <div>
                <h2 className="text-sm font-bold sm:text-base">Sao lưu & Khôi phục cấu hình (.json)</h2>
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  Xuất bộ lọc và quy định. Khôi phục cấu hình KHÔNG ghi đè kho lịch sử sử dụng.
                </p>
              </div>
            </div>
            <span className="shrink-0 text-slate-400 transition-transform group-open:rotate-180">▾</span>
          </summary>

          <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
            <button
              type="button"
              onClick={handleDownloadBackup}
              className="inline-flex items-center justify-center gap-2 rounded-xl border border-kg-lightBorder bg-kg-lightSubtle px-3.5 py-2.5 text-sm font-semibold text-slate-800 transition hover:bg-slate-200/70 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-100 dark:hover:bg-slate-700/70"
            >
              <Download className="h-4 w-4 text-kg-accent dark:text-kg-accentDark" />
              <span>Tải tệp sao lưu (.json)</span>
            </button>
            <button
              type="button"
              onClick={handleCopyBackup}
              className="inline-flex items-center justify-center gap-2 rounded-xl border border-kg-lightBorder bg-kg-lightSubtle px-3.5 py-2.5 text-sm font-semibold text-slate-800 transition hover:bg-slate-200/70 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-100 dark:hover:bg-slate-700/70"
            >
              <Copy className="h-4 w-4 text-kg-accent dark:text-kg-accentDark" />
              <span>Sao chép JSON</span>
            </button>
          </div>

          <div className="border-t border-kg-lightBorder pt-3 dark:border-kg-darkBorder">
            <h3 className="text-xs font-bold uppercase tracking-wide text-slate-600 dark:text-slate-300">
              Sao lưu lịch sử sử dụng (.json) — Tách riêng khỏi cấu hình
            </h3>
            <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
              Xuất lịch sử bền vững theo từng máy tính (kèm mã kiểm tra SHA-256).
            </p>
            <div className="mt-2 flex flex-wrap gap-2">
              {devices.length === 0 ? (
                <span className="text-xs text-slate-400">Chưa có máy tính nào được liên kết.</span>
              ) : (
                devices.map((d) => (
                  <button
                    key={d.deviceId}
                    type="button"
                    onClick={async () => {
                      try {
                        const doc = await firestoreService.exportHistoryBackupJson(d);
                        const blob = new Blob([JSON.stringify(doc, null, 2)], {
                          type: 'application/json',
                        });
                        const url = URL.createObjectURL(blob);
                        const a = document.createElement('a');
                        a.href = url;
                        a.download = `kidguard_history_${d.deviceId}_${new Date().toISOString().slice(0, 10)}.json`;
                        a.click();
                        URL.revokeObjectURL(url);
                        onShowToast(
                          `Đã tải sao lưu lịch sử ${d.deviceName} (${String(doc.recordCount ?? 0)} ngày).`,
                        );
                      } catch (err) {
                        onShowToast(formatFirebaseError(err, 'Không thể xuất lịch sử máy tính.'));
                      }
                    }}
                    className="inline-flex items-center gap-1.5 rounded-xl border border-kg-lightBorder bg-kg-lightSubtle px-3 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-200/70 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-100"
                  >
                    <Download className="h-3.5 w-3.5 text-kg-accent dark:text-kg-accentDark" />
                    <span>Xuất lịch sử: {d.deviceName}</span>
                  </button>
                ))
              )}
            </div>
          </div>

          <div className="border-t border-kg-lightBorder pt-3 dark:border-kg-darkBorder">
            <div className="mb-2 flex items-center justify-between gap-2">
              <span className="text-xs font-semibold uppercase tracking-wide text-slate-500 dark:text-slate-400">
                Khôi phục từ tệp hoặc JSON
              </span>
              <input
                ref={backupFileInputRef}
                type="file"
                accept=".json,application/json"
                onChange={handleBackupFileChange}
                className="hidden"
              />
              <button
                type="button"
                onClick={() => backupFileInputRef.current?.click()}
                className="inline-flex items-center gap-1.5 rounded-xl border border-kg-lightBorder bg-white px-3 py-1.5 text-xs font-semibold text-slate-700 hover:bg-kg-lightSubtle dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-200 dark:hover:bg-kg-darkSubtle"
              >
                <Upload className="h-3.5 w-3.5" />
                <span>Chọn tệp .json</span>
              </button>
            </div>

            <textarea
              rows={4}
              value={restoreJson}
              onChange={(e) => setRestoreJson(e.target.value)}
              placeholder='Dán nội dung tệp kidguard_backup_YYYYMMDD.json vào đây...'
              className="w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg p-3 font-mono text-base text-slate-900 placeholder:font-sans placeholder:text-slate-400 focus:border-kg-accent focus:outline-none focus:ring-2 focus:ring-kg-accent/20 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100 dark:focus:border-kg-accentDark"
            />

            <p className="mt-2 rounded-xl bg-emerald-50 px-3 py-2 text-xs text-emerald-800 dark:bg-emerald-950/30 dark:text-emerald-300">
              An toàn: <strong>Mã bí mật truy cập 1 lần (TOTP)</strong>,{' '}
              <strong>Mã PIN phụ huynh PC</strong> và{' '}
              <strong>danh sách token thông báo đẩy (FCM)</strong> luôn được giữ nguyên, không bao
              giờ bị ghi đè khi khôi phục.
            </p>

            <button
              type="button"
              disabled={!restoreJson.trim() || restoringBackup}
              onClick={() => setConfirmRestoreOpen(true)}
              className="mt-3 flex w-full items-center justify-center gap-2 rounded-xl bg-kg-accent px-4 py-2.5 text-sm font-semibold text-white shadow-sm transition hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark dark:hover:bg-indigo-500"
            >
              <Upload className="h-4 w-4" />
              <span>Khôi phục cấu hình</span>
            </button>
          </div>
        </details>
        )}
        </div>
      </main>

      {/* Modal: Set/Change 4-digit Web App PIN */}
      {appPinModalOpen && (
        <div className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 p-4 backdrop-blur-sm sm:items-center">
          <div className="w-full max-w-sm rounded-3xl border border-kg-lightBorder bg-white p-5 shadow-2xl dark:border-kg-darkBorder dark:bg-kg-darkSurface">
            <div className="flex items-center justify-between">
              <h2 className="text-base font-bold">Thiết lập mã PIN 4 số Web App</h2>
              <button
                type="button"
                onClick={() => !savingAppPin && setAppPinModalOpen(false)}
                className="rounded-xl p-1 text-slate-500 hover:bg-kg-lightSubtle dark:hover:bg-kg-darkSubtle"
                aria-label="Đóng"
              >
                <X className="h-5 w-5" />
              </button>
            </div>
            <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
              Mã PIN này chỉ khóa riêng ứng dụng web trên thiết bị này để con không tự ý thay đổi.
            </p>
            <form onSubmit={handleSaveAppLockPin} className="mt-4 space-y-3">
              <input
                type="password"
                inputMode="numeric"
                maxLength={4}
                value={appPinDraft}
                onChange={(e) => setAppPinDraft(e.target.value.replace(/\D/g, '').slice(0, 4))}
                placeholder="Nhập 4 chữ số (VD: 2580)"
                className="w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2.5 text-center text-base font-bold tracking-[0.4em] tabular-nums text-slate-900 focus:border-kg-accent focus:outline-none focus:ring-2 focus:ring-kg-accent/20 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100"
              />
              <input
                type="password"
                inputMode="numeric"
                maxLength={4}
                value={appPinConfirm}
                onChange={(e) => setAppPinConfirm(e.target.value.replace(/\D/g, '').slice(0, 4))}
                placeholder="Xác nhận lại 4 chữ số"
                className="w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2.5 text-center text-base font-bold tracking-[0.4em] tabular-nums text-slate-900 focus:border-kg-accent focus:outline-none focus:ring-2 focus:ring-kg-accent/20 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100"
              />
              <div className="flex justify-end gap-2 pt-2">
                <button
                  type="button"
                  disabled={savingAppPin}
                  onClick={() => setAppPinModalOpen(false)}
                  className="rounded-xl px-4 py-2 text-sm font-semibold text-slate-600 hover:bg-kg-lightSubtle dark:text-slate-300 dark:hover:bg-kg-darkSubtle"
                >
                  Hủy
                </button>
                <button
                  type="submit"
                  disabled={savingAppPin}
                  className="inline-flex items-center gap-2 rounded-xl bg-kg-accent px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark"
                >
                  {savingAppPin && <Loader2 className="h-4 w-4 animate-spin" />}
                  <span>Lưu mã PIN</span>
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* Modal: Switch Connection Mode (Cloud vs Self-Hosted) */}
      {switchModalOpen && (
        <div className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 p-4 backdrop-blur-sm sm:items-center">
          <div className="max-h-[90vh] w-full max-w-md overflow-y-auto rounded-3xl border border-kg-lightBorder bg-white p-5 shadow-2xl dark:border-kg-darkBorder dark:bg-kg-darkSurface">
            <div className="flex items-center justify-between">
              <h2 className="text-base font-bold">Chuyển chế độ kết nối Firebase</h2>
              <button
                type="button"
                onClick={() => !switchingMode && setSwitchModalOpen(false)}
                className="rounded-xl p-1 text-slate-500 hover:bg-kg-lightSubtle dark:hover:bg-kg-darkSubtle"
                aria-label="Đóng"
              >
                <X className="h-5 w-5" />
              </button>
            </div>
            <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
              Khi đổi chế độ kết nối, bạn sẽ cần đăng nhập lại tài khoản phụ huynh tương ứng.
            </p>

            {/* Option A: Cloud Shared */}
            <div className="mt-4 rounded-2xl border border-kg-lightBorder bg-kg-lightSubtle/50 p-3.5 dark:border-kg-darkBorder dark:bg-kg-darkSubtle/40">
              <div className="flex items-center justify-between gap-2">
                <div className="flex items-center gap-2">
                  <Cloud className="h-5 w-5 text-kg-accent dark:text-kg-accentDark" />
                  <span className="text-sm font-bold">Cloud miễn phí (0 file JSON)</span>
                </div>
                {connectionMode === 'cloud_shared' && (
                  <span className="rounded-full bg-emerald-100 px-2 py-0.5 text-[11px] font-bold text-emerald-700 dark:bg-emerald-950/60 dark:text-emerald-300">
                    Đang dùng
                  </span>
                )}
              </div>
              <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
                Dùng hạ tầng KidGuard Cloud sẵn có, dữ liệu tách biệt hoàn toàn theo từng gia đình.
              </p>
              <button
                type="button"
                disabled={
                  switchingMode ||
                  connectionMode === 'cloud_shared' ||
                  !isCloudDefaultsConfigured()
                }
                onClick={handleSwitchToCloud}
                className="mt-3 flex w-full items-center justify-center gap-2 rounded-xl bg-kg-accent px-4 py-2 text-sm font-semibold text-white transition hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark"
              >
                {switchingMode && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>Chuyển sang Cloud miễn phí</span>
              </button>
            </div>

            {/* Option B: Self-Hosted */}
            <div className="mt-4 space-y-3 rounded-2xl border border-kg-lightBorder p-3.5 dark:border-kg-darkBorder">
              <div className="flex items-center justify-between gap-2">
                <div className="flex items-center gap-2">
                  <Server className="h-5 w-5 text-emerald-500" />
                  <span className="text-sm font-bold">Tự chủ Firebase riêng</span>
                </div>
                {connectionMode === 'self_hosted' && (
                  <span className="rounded-full bg-emerald-100 px-2 py-0.5 text-[11px] font-bold text-emerald-700 dark:bg-emerald-950/60 dark:text-emerald-300">
                    Đang dùng
                  </span>
                )}
              </div>

              {savedSelfHosted && connectionMode !== 'self_hosted' && (
                <button
                  type="button"
                  disabled={switchingMode}
                  onClick={handleReuseSavedSelfHosted}
                  className="flex w-full items-center justify-center gap-2 rounded-xl border border-emerald-200 bg-emerald-50 px-3 py-2 text-xs font-semibold text-emerald-800 hover:bg-emerald-100 dark:border-emerald-500/30 dark:bg-emerald-950/30 dark:text-emerald-200"
                >
                  <span>Dùng lại dự án đã lưu: {savedSelfHosted.projectId}</span>
                </button>
              )}

              <div className="grid grid-cols-2 gap-2">
                <button
                  type="button"
                  disabled={switchingMode}
                  onClick={() => setQrModalOpen(true)}
                  className="inline-flex items-center justify-center gap-1.5 rounded-xl border border-kg-lightBorder bg-kg-lightSubtle px-3 py-2 text-xs font-semibold text-slate-800 hover:bg-slate-200/70 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-100"
                >
                  <QrCode className="h-4 w-4 text-kg-accent dark:text-kg-accentDark" />
                  <span>Quét QR từ PC</span>
                </button>
                <input
                  ref={selfHostedFileInputRef}
                  type="file"
                  accept=".json,application/json"
                  onChange={handleSelfHostedFileChange}
                  className="hidden"
                />
                <button
                  type="button"
                  disabled={switchingMode}
                  onClick={() => selfHostedFileInputRef.current?.click()}
                  className="inline-flex items-center justify-center gap-1.5 rounded-xl border border-kg-lightBorder bg-kg-lightSubtle px-3 py-2 text-xs font-semibold text-slate-800 hover:bg-slate-200/70 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-100"
                >
                  <Upload className="h-4 w-4 text-kg-accent dark:text-kg-accentDark" />
                  <span>Chọn tệp JSON</span>
                </button>
              </div>

              <textarea
                rows={4}
                value={selfHostedJson}
                onChange={(e) => setSelfHostedJson(e.target.value)}
                placeholder="Dán nội dung google-services.json, Web Config JSON hoặc mã QR JSON..."
                className="w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg p-3 font-mono text-base text-slate-900 placeholder:font-sans placeholder:text-slate-400 focus:border-kg-accent focus:outline-none focus:ring-2 focus:ring-kg-accent/20 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100"
              />

              <button
                type="button"
                disabled={switchingMode || !selfHostedJson.trim()}
                onClick={() => handleActivateSelfHostedRaw(selfHostedJson)}
                className="flex w-full items-center justify-center gap-2 rounded-xl bg-emerald-600 px-4 py-2.5 text-sm font-semibold text-white transition hover:bg-emerald-700 disabled:opacity-50"
              >
                {switchingMode && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>Áp dụng cấu hình Firebase riêng</span>
              </button>
            </div>
          </div>
        </div>
      )}

      {/* QR Scanner Modal */}
      <QrScannerModal
        isOpen={qrModalOpen}
        onClose={() => setQrModalOpen(false)}
        onScanSuccess={handleQrScanned}
      />

      {/* Confirm Restore Backup Modal */}
      {confirmRestoreOpen && (
        <div className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 p-4 backdrop-blur-sm sm:items-center">
          <div className="w-full max-w-sm rounded-3xl border border-kg-lightBorder bg-white p-5 shadow-2xl dark:border-kg-darkBorder dark:bg-kg-darkSurface">
            <h2 className="text-base font-bold">Xác nhận khôi phục cấu hình?</h2>
            <p className="mt-2 text-sm text-slate-600 dark:text-slate-300">
              Các giới hạn thời gian, tùy chọn bảo vệ và danh sách từ khóa trong tệp JSON sẽ ghi đè
              cấu hình hiện tại. Mã bí mật TOTP 1 lần, Mã PIN PC và token thông báo đẩy (FCM) vẫn
              được giữ nguyên.
            </p>
            <div className="mt-5 flex justify-end gap-2">
              <button
                type="button"
                disabled={restoringBackup}
                onClick={() => setConfirmRestoreOpen(false)}
                className="rounded-xl px-4 py-2 text-sm font-semibold text-slate-600 hover:bg-kg-lightSubtle dark:text-slate-300 dark:hover:bg-kg-darkSubtle"
              >
                Hủy
              </button>
              <button
                type="button"
                disabled={restoringBackup}
                onClick={handleConfirmRestoreBackup}
                className="inline-flex items-center gap-2 rounded-xl bg-kg-accent px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark"
              >
                {restoringBackup && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>Khôi phục ngay</span>
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Confirm Sign Out Modal */}
      {confirmSignOutOpen && (
        <div className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 p-4 backdrop-blur-sm sm:items-center">
          <div className="w-full max-w-sm rounded-3xl border border-kg-lightBorder bg-white p-5 shadow-2xl dark:border-kg-darkBorder dark:bg-kg-darkSurface">
            <h2 className="text-base font-bold">Đăng xuất khỏi KidGuard?</h2>
            <p className="mt-2 text-sm text-slate-600 dark:text-slate-300">
              Thiết bị này sẽ ngừng nhận thông báo đẩy từ máy tính của con cho tới khi bạn đăng nhập
              lại.
            </p>
            <div className="mt-5 flex justify-end gap-2">
              <button
                type="button"
                disabled={signingOut}
                onClick={() => setConfirmSignOutOpen(false)}
                className="rounded-xl px-4 py-2 text-sm font-semibold text-slate-600 hover:bg-kg-lightSubtle dark:text-slate-300 dark:hover:bg-kg-darkSubtle"
              >
                Hủy
              </button>
              <button
                type="button"
                disabled={signingOut}
                onClick={handleConfirmSignOut}
                className="inline-flex items-center gap-2 rounded-xl bg-red-600 px-4 py-2 text-sm font-semibold text-white hover:bg-red-700 disabled:opacity-50"
              >
                {signingOut && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>Đăng xuất</span>
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
