import { useState, type FormEvent } from 'react';
import {
  Ban,
  BookOpen,
  ChevronDown,
  ChevronUp,
  Gamepad2,
  Globe,
  GraduationCap,
  Laptop,
  Loader2,
  Plus,
  RotateCcw,
  Search,
  Shield,
  ShieldBan,
  ShieldCheck,
  Sparkles,
  Tag,
  X,
} from 'lucide-react';

import {
  CompactSectionHeader,
  SelectionSheet,
  SettingsGroup,
  SettingsRow,
  SettingsSwitchRow,
} from '../components/CompactSettings';
import { firestoreService } from '../services/firestoreService';
import type { GlobalConfig, RuleFieldKey } from '../types/models';
import { BLOCKED_SERVICE_CATALOG } from '../utils/defaults';
import { formatFirebaseError } from '../utils/firebaseErrorFormatter';

interface RulesScreenProps {
  globalConfig: GlobalConfig;
  onOpenBlockedLogs?: () => void;
  onShowToast: (msg: string) => void;
}

interface RuleGroupDef {
  field: RuleFieldKey;
  title: string;
  subtitle: string;
  placeholder: string;
  stripPath: boolean;
  canRestoreDefaults: boolean;
  chipTone: 'danger' | 'safe' | 'edu' | 'accent';
}

interface RuleSectionDef {
  id: string;
  title: string;
  description: string;
  icon: 'ban' | 'tag' | 'safe' | 'sparkle' | 'edu' | 'gamepad' | 'studyApp' | 'exam';
  groups: RuleGroupDef[];
}

const RULE_SECTIONS: readonly RuleSectionDef[] = [
  {
    id: 'blockedDomainKeywords',
    title: '1. Từ khóa chặn tên miền',
    description: 'Chặn mọi trang web có tên miền chứa các từ khóa nhạy cảm hoặc cờ bạc.',
    icon: 'ban',
    groups: [
      {
        field: 'blockedDomainKeywords',
        title: 'Từ khóa tên miền bị chặn',
        subtitle: 'Ví dụ: porn, taixiu, casino...',
        placeholder: 'Nhập từ khóa tên miền cần chặn...',
        stripPath: false,
        canRestoreDefaults: true,
        chipTone: 'danger',
      },
    ],
  },
  {
    id: 'blockedTitleKeywords',
    title: '2. Từ khóa tiêu đề web',
    description: 'Chặn tab trình duyệt khi tiêu đề trang chứa nội dung không phù hợp.',
    icon: 'tag',
    groups: [
      {
        field: 'blockedTitleKeywords',
        title: 'Từ khóa tiêu đề bị chặn',
        subtitle: 'Ví dụ: phim 18+, tài xỉu...',
        placeholder: 'Nhập từ khóa tiêu đề cần chặn...',
        stripPath: false,
        canRestoreDefaults: true,
        chipTone: 'danger',
      },
    ],
  },
  {
    id: 'whitelistDomainKeywords',
    title: '3. Ngoại lệ tên miền',
    description: 'Các trang học tập, báo chí hoặc tên miền tin cậy không bị chặn nhầm.',
    icon: 'safe',
    groups: [
      {
        field: 'whitelistDomainKeywords',
        title: 'Tên miền được phép (Whitelist)',
        subtitle: 'Tự động chuẩn hóa bỏ https:// và đường dẫn.',
        placeholder: 'Ví dụ: edu.vn, wikipedia.org...',
        stripPath: true,
        canRestoreDefaults: true,
        chipTone: 'safe',
      },
    ],
  },
  {
    id: 'whitelistTitleKeywords',
    title: '4. Ngoại lệ tiêu đề web',
    description: 'Cho phép trang khi tiêu đề tab chứa từ khóa an toàn như lớp học online.',
    icon: 'sparkle',
    groups: [
      {
        field: 'whitelistTitleKeywords',
        title: 'Tiêu đề web được phép',
        subtitle: 'Ví dụ: google classroom, olm.vn...',
        placeholder: 'Nhập từ khóa tiêu đề ngoại lệ...',
        stripPath: false,
        canRestoreDefaults: true,
        chipTone: 'safe',
      },
    ],
  },
  {
    id: 'educationalYoutubeKeywords',
    title: '5. Từ khóa YouTube học tập',
    description: 'Cho phép video YouTube chứa các từ khóa học bài khi bật Giờ học tập trung.',
    icon: 'edu',
    groups: [
      {
        field: 'educationalYoutubeKeywords',
        title: 'Từ khóa YouTube học tập',
        subtitle: 'Ví dụ: toán, tiếng anh, bài giảng, scratch...',
        placeholder: 'Nhập chủ đề học tập trên YouTube...',
        stripPath: false,
        canRestoreDefaults: true,
        chipTone: 'edu',
      },
    ],
  },
  {
    id: 'customAndEntertainment',
    title: '6. Chặn riêng & Theo dõi giải trí',
    description:
      'Quản lý tên miền chặn riêng, danh sách Game PC và từ khóa web giải trí cần tính giờ.',
    icon: 'gamepad',
    groups: [
      {
        field: 'customBlockedDomains',
        title: 'Tên miền chặn riêng',
        subtitle: 'Chặn cứng các tên miền bạn muốn cấm tuyệt đối (tự bỏ đường dẫn).',
        placeholder: 'Ví dụ: tiktok.com, facebook.com...',
        stripPath: true,
        canRestoreDefaults: false,
        chipTone: 'danger',
      },
      {
        field: 'monitoredGames',
        title: 'Game PC theo dõi',
        subtitle: 'Tên tiến trình .exe của game PC sẽ bị tính vào thời lượng chơi.',
        placeholder: 'Ví dụ: RobloxPlayerBeta, javaw...',
        stripPath: false,
        canRestoreDefaults: true,
        chipTone: 'accent',
      },
      {
        field: 'monitoredWebKeywords',
        title: 'Từ khóa web giải trí',
        subtitle: 'Tiêu đề/tên web giải trí (YouTube, Poki, Roblox...) bị tính giờ chơi.',
        placeholder: 'Ví dụ: YouTube, Poki, CrazyGames...',
        stripPath: false,
        canRestoreDefaults: true,
        chipTone: 'accent',
      },
    ],
  },
  {
    id: 'alwaysAllowedApps',
    title: '7. Ứng dụng học tập — Luôn cho phép',
    description:
      'Các ứng dụng học tập/văn phòng không bao giờ bị chặn hay tính vào thời gian giải trí.',
    icon: 'studyApp',
    groups: [
      {
        field: 'alwaysAllowedApps',
        title: 'Ứng dụng học tập luôn cho phép',
        subtitle: 'Tên tiến trình .exe (VD: winword, excel, zoom, teams, code, scratch...).',
        placeholder: 'Nhập tên tiến trình ứng dụng học tập...',
        stripPath: false,
        canRestoreDefaults: true,
        chipTone: 'safe',
      },
    ],
  },
  {
    id: 'examAllowedDomains',
    title: '8. Trang học tập cho Chế độ Mùa thi',
    description:
      'Danh sách tên miền duy nhất được phép truy cập khi phụ huynh bật Chế độ Mùa thi.',
    icon: 'exam',
    groups: [
      {
        field: 'examAllowedDomains',
        title: 'Tên miền được phép trong Mùa thi',
        subtitle: 'Tự động chuẩn hóa bỏ https:// và đường dẫn (VD: olm.vn, azota.vn).',
        placeholder: 'Nhập tên miền học tập/thi cử...',
        stripPath: true,
        canRestoreDefaults: true,
        chipTone: 'edu',
      },
    ],
  },
];

function renderSectionIcon(icon: RuleSectionDef['icon']) {
  switch (icon) {
    case 'ban':
      return <Ban className="h-5 w-5 text-red-500" />;
    case 'tag':
      return <Tag className="h-5 w-5 text-amber-500" />;
    case 'safe':
      return <ShieldCheck className="h-5 w-5 text-emerald-500" />;
    case 'sparkle':
      return <Sparkles className="h-5 w-5 text-teal-500" />;
    case 'edu':
      return <BookOpen className="h-5 w-5 text-indigo-500" />;
    case 'gamepad':
      return <Gamepad2 className="h-5 w-5 text-kg-accent dark:text-kg-accentDark" />;
    case 'studyApp':
      return <Laptop className="h-5 w-5 text-emerald-600 dark:text-emerald-400" />;
    case 'exam':
      return <GraduationCap className="h-5 w-5 text-teal-600 dark:text-teal-400" />;
  }
}

function getChipStyles(tone: RuleGroupDef['chipTone']): string {
  switch (tone) {
    case 'danger':
      return 'border-red-200 bg-red-50/90 text-red-800 dark:border-red-500/30 dark:bg-red-950/30 dark:text-red-200';
    case 'safe':
      return 'border-emerald-200 bg-emerald-50/90 text-emerald-800 dark:border-emerald-500/30 dark:bg-emerald-950/30 dark:text-emerald-200';
    case 'edu':
      return 'border-indigo-200 bg-indigo-50/90 text-indigo-800 dark:border-indigo-500/30 dark:bg-indigo-950/30 dark:text-indigo-200';
    case 'accent':
      return 'border-kg-lightBorder bg-kg-lightSubtle text-slate-800 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200';
  }
}

const WEB_SECTION_IDS = new Set([
  'blockedDomainKeywords',
  'blockedTitleKeywords',
  'whitelistDomainKeywords',
  'whitelistTitleKeywords',
  'educationalYoutubeKeywords',
]);

export function RulesScreen({ globalConfig, onOpenBlockedLogs, onShowToast }: RulesScreenProps) {
  const [activeSheet, setActiveSheet] = useState<'overview' | 'web' | 'apps' | 'exceptions'>('overview');
  const [searchQuery, setSearchQuery] = useState('');
  const [openModal, setOpenModal] = useState<
    null | 'preset' | 'harmful' | 'youtube' | 'games' | 'ai' | 'social'
  >(null);
  const [expandedSections, setExpandedSections] = useState<Record<string, boolean>>({
    blockedDomainKeywords: false,
    blockedTitleKeywords: false,
    whitelistDomainKeywords: false,
    whitelistTitleKeywords: false,
    educationalYoutubeKeywords: false,
    customAndEntertainment: false,
    alwaysAllowedApps: false,
    examAllowedDomains: false,
  });
  const [draftInputs, setDraftInputs] = useState<Partial<Record<RuleFieldKey, string>>>({});
  const [busyField, setBusyField] = useState<RuleFieldKey | null>(null);
  const [busyServiceId, setBusyServiceId] = useState<string | null>(null);
  const [confirmRestore, setConfirmRestore] = useState<{
    field: RuleFieldKey;
    title: string;
  } | null>(null);

  const normalizedSearch = searchQuery.trim().toLowerCase();

  const handleToggleService = async (serviceId: string, label: string, nextBlocked: boolean) => {
    setBusyServiceId(serviceId);
    try {
      await firestoreService.toggleBlockedService(serviceId, nextBlocked);
      onShowToast(
        nextBlocked ? `Đã bật chặn nhanh ${label}.` : `Đã bỏ chặn dịch vụ ${label}.`,
      );
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể cập nhật trạng thái chặn dịch vụ.'));
    } finally {
      setBusyServiceId(null);
    }
  };

  const toggleSection = (sectionId: string) => {
    setExpandedSections((prev) => ({
      ...prev,
      [sectionId]: !prev[sectionId],
    }));
  };

  const handleAddRule = async (
    e: FormEvent,
    group: RuleGroupDef,
  ) => {
    e.preventDefault();
    const raw = (draftInputs[group.field] ?? '').trim();
    if (!raw) {
      onShowToast('Vui lòng nhập từ khóa hoặc tên miền trước khi thêm.');
      return;
    }

    setBusyField(group.field);
    try {
      const added = await firestoreService.addRuleItem(group.field, raw, {
        stripPath: group.stripPath,
      });
      setDraftInputs((prev) => ({ ...prev, [group.field]: '' }));
      onShowToast(`Đã thêm "${added}" vào ${group.title}.`);
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể thêm quy tắc mới.'));
    } finally {
      setBusyField(null);
    }
  };

  const handleRemoveRule = async (field: RuleFieldKey, item: string) => {
    setBusyField(field);
    try {
      await firestoreService.removeRuleItem(field, item);
      onShowToast(`Đã xóa "${item}".`);
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể xóa mục này.'));
    } finally {
      setBusyField(null);
    }
  };

  const handleConfirmRestore = async () => {
    if (!confirmRestore) return;
    setBusyField(confirmRestore.field);
    try {
      await firestoreService.restoreDefaultRules(confirmRestore.field);
      onShowToast(`Đã nạp lại bộ mặc định cho "${confirmRestore.title}".`);
      setConfirmRestore(null);
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể nạp bộ mặc định.'));
    } finally {
      setBusyField(null);
    }
  };

  const blockedSet = new Set(globalConfig.blockedServices);
  const socialIds = ['tiktok', 'facebook', 'discord', 'twitch'] as const;
  const socialBlockedCount = socialIds.filter((id) => blockedSet.has(id)).length;
  const gameBlockedCount = (['roblox', 'steam'] as const).filter((id) => blockedSet.has(id)).length;

  const presetLabel =
    globalConfig.protectionPreset === 'strict'
      ? 'Nghiêm ngặt'
      : globalConfig.protectionPreset === 'basic'
        ? 'Cơ bản'
        : 'Tùy chỉnh';

  const harmfulEnabledCount =
    (globalConfig.enforceSafeSearch ? 1 : 0) +
    (globalConfig.enforceYoutubeRestrictedMode ? 1 : 0);

  const youtubeLabel =
    globalConfig.youtubeMode === 'block'
      ? 'Chặn'
      : globalConfig.youtubeMode === 'educational_only'
        ? 'Chỉ học tập'
        : 'Cho phép';

  const baseGameLabel =
    globalConfig.gameMode === 'block_list'
      ? 'Chặn theo danh sách'
      : globalConfig.gameMode === 'allow'
        ? 'Cho phép'
        : 'Theo hạn mức';
  const gameLabel =
    gameBlockedCount > 0 && globalConfig.gameMode !== 'block_list'
      ? `${baseGameLabel} · ${gameBlockedCount} dịch vụ bị chặn`
      : baseGameLabel;

  const aiLabel =
    globalConfig.aiMode === 'block_listed'
      ? 'Chặn các dịch vụ đã liệt kê'
      : globalConfig.aiMode === 'block_in_study'
        ? 'Chặn khi học'
        : globalConfig.aiMode === 'block_in_exam'
          ? 'Chặn khi làm bài'
          : blockedSet.has('ai_chat')
            ? 'Chặn các dịch vụ đã liệt kê'
            : 'Cho phép';

  const applyPresetWithConfirm = async (presetId: 'basic' | 'strict') => {
    const isStrict = presetId === 'strict';
    const ok = window.confirm(
      isStrict
        ? 'Áp dụng chế độ Nghiêm ngặt cho tất cả máy tính? Sẽ bật SafeSearch, YouTube Chỉ học tập, Game Chặn theo danh sách, AI Chặn khi học và chặn TikTok/Facebook/Discord/Twitch/Roblox/Steam. Danh sách từ khóa riêng được giữ nguyên.'
        : 'Áp dụng chế độ Cơ bản cho tất cả máy tính? Sẽ bật lọc độc hại + SafeSearch, YouTube Cho phép, Game Theo hạn mức, AI Cho phép. Danh sách từ khóa riêng được giữ nguyên.',
    );
    if (!ok) return;
    setBusyServiceId('preset');
    try {
      await firestoreService.updateGlobalProtectionFields(
        isStrict
          ? {
              enforceSafeSearch: true,
              youtubeMode: 'educational_only',
              gameMode: 'block_list',
              aiMode: 'block_in_study',
              blockedServices: ['tiktok', 'facebook', 'discord', 'twitch', 'roblox', 'steam'],
              protectionPreset: 'strict',
            }
          : {
              enforceSafeSearch: true,
              youtubeMode: 'allow',
              gameMode: 'quota',
              aiMode: 'allow',
              blockedServices: [],
              protectionPreset: 'basic',
            },
        false,
      );
      setOpenModal(null);
      onShowToast(isStrict ? 'Đã áp dụng chế độ Nghiêm ngặt.' : 'Đã áp dụng chế độ Cơ bản.');
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể áp dụng chế độ bảo vệ.'));
    } finally {
      setBusyServiceId(null);
    }
  };

  return (
    <div className="min-h-screen bg-kg-lightBg pb-28 text-slate-900 dark:bg-kg-darkBg dark:text-slate-100">
      {/* Compact Header */}
      <header className="sticky top-0 z-30 border-b border-kg-lightBorder bg-white/95 backdrop-blur-md pt-safe dark:border-kg-darkBorder dark:bg-kg-darkSurface/95">
        <div className="mx-auto max-w-2xl px-4 py-3">
          <div className="flex items-center gap-2.5">
            {activeSheet !== 'overview' && (
              <button
                type="button"
                onClick={() => {
                  setActiveSheet('overview');
                  setSearchQuery('');
                }}
                aria-label="Quay lại Bảo vệ"
                className="shrink-0 rounded-full p-1.5 text-slate-600 hover:bg-slate-100 dark:text-slate-300 dark:hover:bg-slate-800"
              >
                ←
              </button>
            )}
            <div className="min-w-0">
              <h1 className="truncate text-xl font-bold tracking-tight">
                {activeSheet === 'web'
                  ? 'Website và từ khóa'
                  : activeSheet === 'apps'
                    ? 'Ứng dụng'
                    : activeSheet === 'exceptions'
                      ? 'Danh sách ngoại lệ'
                      : 'Bảo vệ'}
              </h1>
              {activeSheet === 'overview' && (
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  Áp dụng cho tất cả máy tính
                </p>
              )}
            </div>
          </div>

          {activeSheet !== 'overview' && (
            <div className="relative mt-2.5">
              <Search className="pointer-events-none absolute left-3.5 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
              <input
                type="search"
                value={searchQuery}
                onChange={(e) => setSearchQuery(e.target.value)}
                placeholder="Tìm nhanh từ khóa, tên miền, game..."
                className="w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg py-2 pl-10 pr-10 text-base text-slate-900 placeholder:text-slate-400 focus:border-kg-accent focus:outline-none dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100"
              />
              {searchQuery && (
                <button
                  type="button"
                  onClick={() => setSearchQuery('')}
                  aria-label="Xóa tìm kiếm"
                  className="absolute right-2.5 top-1/2 -translate-y-1/2 rounded-lg p-1 text-slate-400 hover:bg-slate-200/70"
                >
                  <X className="h-4 w-4" />
                </button>
              )}
            </div>
          )}
        </div>
      </header>

      <main key={activeSheet} className="kg-tab-enter mx-auto max-w-2xl space-y-3 px-4 pt-3">
        {activeSheet === 'overview' && (
          <>
            <SettingsGroup>
              <SettingsRow
                icon={<Shield className="h-5 w-5" />}
                title="Chế độ bảo vệ"
                value={presetLabel}
                onClick={() => setOpenModal('preset')}
              />
              <SettingsRow
                icon={<ShieldBan className="h-5 w-5 text-rose-600 dark:text-rose-400" />}
                title="Nội dung độc hại"
                value={`${harmfulEnabledCount}/2 đang bật`}
                onClick={() => setOpenModal('harmful')}
              />
            </SettingsGroup>

            <CompactSectionHeader title="Dịch vụ và giải trí" />
            <SettingsGroup>
              <SettingsRow
                icon={<Globe className="h-5 w-5 text-red-500" />}
                title="YouTube"
                value={youtubeLabel}
                onClick={() => setOpenModal('youtube')}
              />
              <SettingsRow
                icon={<Gamepad2 className="h-5 w-5 text-indigo-500" />}
                title="Trò chơi"
                value={gameLabel}
                onClick={() => setOpenModal('games')}
              />
              <SettingsRow
                icon={<Sparkles className="h-5 w-5 text-violet-500" />}
                title="Trợ lý AI"
                value={aiLabel}
                onClick={() => setOpenModal('ai')}
              />
              <SettingsRow
                icon={<Shield className="h-5 w-5 text-sky-500" />}
                title="Mạng xã hội"
                value={`Chặn ${socialBlockedCount}/4`}
                onClick={() => setOpenModal('social')}
              />
            </SettingsGroup>

            <CompactSectionHeader title="Quản lý nâng cao" />
            <SettingsGroup>
              <SettingsRow
                icon={<Search className="h-5 w-5" />}
                title="Website và từ khóa"
                value="Quản lý"
                onClick={() => setActiveSheet('web')}
              />
              <SettingsRow
                icon={<Gamepad2 className="h-5 w-5" />}
                title="Ứng dụng"
                value="Quản lý"
                onClick={() => setActiveSheet('apps')}
              />
              <SettingsRow
                icon={<Globe className="h-5 w-5" />}
                title="Danh sách ngoại lệ"
                value="Quản lý"
                onClick={() => setActiveSheet('exceptions')}
              />
              {onOpenBlockedLogs && (
                <SettingsRow
                  icon={<Shield className="h-5 w-5 text-amber-600 dark:text-amber-400" />}
                  title="Lịch sử chặn"
                  value="Xem"
                  onClick={onOpenBlockedLogs}
                />
              )}
            </SettingsGroup>

            {/* Bottom Sheets */}
            <SelectionSheet
              open={openModal === 'preset'}
              title="Chế độ bảo vệ"
              subtitle="Áp dụng cho tất cả máy tính trong gia đình"
              options={[
                { value: 'basic', label: 'Cơ bản', subtitle: 'Lọc độc hại & SafeSearch' },
                { value: 'strict', label: 'Nghiêm ngặt', subtitle: 'Chặn thêm mạng xã hội, game & YouTube giải trí' },
                { value: 'custom', label: 'Tùy chỉnh', subtitle: 'Giữ nguyên thiết lập riêng của bạn' },
              ]}
              value={(globalConfig.protectionPreset || 'custom') as 'basic' | 'strict' | 'custom'}
              onSelect={(val) => {
                if (val === 'custom') {
                  setOpenModal(null);
                  return;
                }
                void applyPresetWithConfirm(val);
              }}
              onClose={() => setOpenModal(null)}
            />

            <SelectionSheet
              open={openModal === 'harmful'}
              title="Nội dung độc hại"
              subtitle="Các bộ lọc DNS thực tế đang được PC Agent hỗ trợ"
              onClose={() => setOpenModal(null)}
              footer={
                <SettingsGroup>
                  <SettingsSwitchRow
                    title="Tìm kiếm an toàn (SafeSearch)"
                    subtitle="Áp dụng cho Google, Bing, DuckDuckGo và chặn web độc hại"
                    checked={Boolean(globalConfig.enforceSafeSearch)}
                    busy={busyServiceId === 'safeSearch'}
                    onChange={async (next) => {
                      setBusyServiceId('safeSearch');
                      try {
                        await firestoreService.updateGlobalProtectionFields({ enforceSafeSearch: next });
                        onShowToast(next ? 'Đã bật SafeSearch.' : 'Đã tắt SafeSearch.');
                      } catch (err) {
                        onShowToast(formatFirebaseError(err, 'Không thể lưu thay đổi.'));
                      } finally {
                        setBusyServiceId(null);
                      }
                    }}
                  />
                  <SettingsSwitchRow
                    title="Chế độ hạn chế YouTube"
                    subtitle="Ẩn video 18+ và nội dung nhạy cảm"
                    checked={Boolean(globalConfig.enforceYoutubeRestrictedMode)}
                    busy={busyServiceId === 'ytRestrict'}
                    onChange={async (next) => {
                      setBusyServiceId('ytRestrict');
                      try {
                        await firestoreService.updateGlobalProtectionFields({ enforceYoutubeRestrictedMode: next });
                        onShowToast(next ? 'Đã bật chế độ hạn chế YouTube.' : 'Đã tắt chế độ hạn chế YouTube.');
                      } catch (err) {
                        onShowToast(formatFirebaseError(err, 'Không thể lưu thay đổi.'));
                      } finally {
                        setBusyServiceId(null);
                      }
                    }}
                  />
                </SettingsGroup>
              }
            />

            <SelectionSheet
              open={openModal === 'youtube'}
              title="YouTube"
              options={[
                { value: 'allow', label: 'Cho phép' },
                { value: 'educational_only', label: 'Chỉ học tập' },
                { value: 'block', label: 'Chặn' },
              ]}
              value={(globalConfig.youtubeMode || 'allow') as 'allow' | 'educational_only' | 'block'}
              onSelect={(val) => {
                void firestoreService
                  .updateGlobalProtectionFields({ youtubeMode: val })
                  .then(() => {
                    setOpenModal(null);
                    onShowToast('Đã cập nhật chế độ YouTube.');
                  })
                  .catch((err) => onShowToast(formatFirebaseError(err, 'Không thể lưu thay đổi.')));
              }}
              onClose={() => setOpenModal(null)}
            />

            <SelectionSheet
              open={openModal === 'games'}
              title="Trò chơi"
              options={[
                { value: 'allow', label: 'Cho phép' },
                { value: 'quota', label: 'Theo hạn mức' },
                { value: 'block_list', label: 'Chặn theo danh sách' },
              ]}
              value={(globalConfig.gameMode || 'quota') as 'allow' | 'quota' | 'block_list'}
              onSelect={(val) => {
                void firestoreService
                  .updateGlobalProtectionFields({ gameMode: val })
                  .then(() => onShowToast('Đã cập nhật chế độ Trò chơi.'))
                  .catch((err) => onShowToast(formatFirebaseError(err, 'Không thể lưu thay đổi.')));
              }}
              onClose={() => setOpenModal(null)}
              footer={
                <div className="space-y-2">
                  <CompactSectionHeader title="Chặn riêng dịch vụ" />
                  <SettingsGroup>
                    <SettingsSwitchRow
                      title="Roblox"
                      checked={blockedSet.has('roblox')}
                      busy={busyServiceId === 'roblox'}
                      onChange={(next) => void handleToggleService('roblox', 'Roblox', next)}
                    />
                    <SettingsSwitchRow
                      title="Steam"
                      checked={blockedSet.has('steam')}
                      busy={busyServiceId === 'steam'}
                      onChange={(next) => void handleToggleService('steam', 'Steam', next)}
                    />
                  </SettingsGroup>
                  <button
                    type="button"
                    onClick={() => {
                      setOpenModal(null);
                      setActiveSheet('apps');
                    }}
                    className="w-full rounded-xl border border-kg-lightBorder bg-white py-2.5 text-sm font-semibold text-kg-accent dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:text-kg-accentDark"
                  >
                    Quản lý danh sách game
                  </button>
                </div>
              }
            />

            <SelectionSheet
              open={openModal === 'ai'}
              title="Trợ lý AI"
              subtitle="Không chặn nhầm KidStudy; giữ bảo vệ khi thi"
              options={[
                { value: 'allow', label: 'Cho phép' },
                { value: 'block_in_study', label: 'Chặn khi học' },
                { value: 'block_in_exam', label: 'Chặn khi làm bài' },
                { value: 'block_listed', label: 'Chặn các dịch vụ AI đã liệt kê' },
              ]}
              value={(globalConfig.aiMode || (blockedSet.has('ai_chat') ? 'block_listed' : 'allow')) as 'allow' | 'block_in_study' | 'block_in_exam' | 'block_listed'}
              onSelect={(val) => {
                void firestoreService
                  .updateGlobalProtectionFields({ aiMode: val })
                  .then(() => {
                    setOpenModal(null);
                    onShowToast('Đã cập nhật chế độ Trợ lý AI.');
                  })
                  .catch((err) => onShowToast(formatFirebaseError(err, 'Không thể lưu thay đổi.')));
              }}
              onClose={() => setOpenModal(null)}
            />

            <SelectionSheet
              open={openModal === 'social'}
              title="Mạng xã hội"
              subtitle="Bật công tắc để chặn riêng dịch vụ"
              onClose={() => setOpenModal(null)}
              footer={
                <SettingsGroup>
                  {BLOCKED_SERVICE_CATALOG.filter((s) =>
                    socialIds.includes(s.id as (typeof socialIds)[number]),
                  ).map((service) => (
                    <SettingsSwitchRow
                      key={service.id}
                      title={service.label}
                      checked={blockedSet.has(service.id)}
                      busy={busyServiceId === service.id}
                      onChange={(next) => void handleToggleService(service.id, service.label, next)}
                    />
                  ))}
                </SettingsGroup>
              }
            />
          </>
        )}

        {activeSheet !== 'overview' &&
          RULE_SECTIONS.filter((section) =>
            activeSheet === 'web'
              ? WEB_SECTION_IDS.has(section.id)
              : activeSheet === 'exceptions'
                ? section.id.toLowerCase().includes('whitelist') || section.id === 'alwaysAllowedApps' || section.id === 'examAllowedDomains'
                : !WEB_SECTION_IDS.has(section.id),
          ).map((section) => {
          const sectionTotal = section.groups.reduce(
            (sum, g) => sum + globalConfig[g.field].length,
            0,
          );
          const sectionFilteredCount = section.groups.reduce((sum, g) => {
            const list = globalConfig[g.field];
            if (!normalizedSearch) return sum + list.length;
            return (
              sum + list.filter((item) => item.toLowerCase().includes(normalizedSearch)).length
            );
          }, 0);

          const isExpanded = normalizedSearch ? sectionFilteredCount > 0 : Boolean(expandedSections[section.id]);

          return (
            <section
              key={section.id}
              className="overflow-hidden rounded-2xl border border-kg-lightBorder bg-white shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface"
            >
              <button
                type="button"
                onClick={() => toggleSection(section.id)}
                className="flex w-full items-center justify-between gap-3 px-4 py-3.5 text-left transition hover:bg-kg-lightSubtle/50 dark:hover:bg-kg-darkSubtle/40"
              >
                <div className="flex min-w-0 items-center gap-3">
                  <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-kg-lightSubtle dark:bg-kg-darkSubtle">
                    {renderSectionIcon(section.icon)}
                  </div>
                  <div className="min-w-0">
                    <div className="flex items-center gap-2">
                      <h2 className="truncate text-sm font-bold sm:text-base">{section.title}</h2>
                      <span className="shrink-0 rounded-full bg-kg-lightSubtle px-2 py-0.5 text-xs font-semibold text-slate-600 tabular-nums dark:bg-kg-darkSubtle dark:text-slate-300">
                        {normalizedSearch
                          ? `${sectionFilteredCount}/${sectionTotal}`
                          : sectionTotal}
                      </span>
                    </div>
                    <p className="mt-0.5 line-clamp-2 text-xs text-slate-500 dark:text-slate-400">
                      {section.description}
                    </p>
                  </div>
                </div>
                <div className="shrink-0 text-slate-400">
                  {isExpanded ? (
                    <ChevronUp className="h-5 w-5" />
                  ) : (
                    <ChevronDown className="h-5 w-5" />
                  )}
                </div>
              </button>

              {isExpanded && (
                <div className="divide-y divide-kg-lightBorder border-t border-kg-lightBorder px-4 pb-4 pt-2 dark:divide-kg-darkBorder dark:border-kg-darkBorder">
                  {section.groups.map((group) => {
                    const allItems = globalConfig[group.field];
                    const visibleItems = normalizedSearch
                      ? allItems.filter((item) => item.toLowerCase().includes(normalizedSearch))
                      : allItems;
                    const isBusy = busyField === group.field;

                    return (
                      <div key={group.field} className="space-y-3 py-3 first:pt-2 last:pb-0">
                        <div className="flex flex-wrap items-center justify-between gap-2">
                          <div>
                            <div className="flex items-center gap-2">
                              <h3 className="text-sm font-semibold text-slate-800 dark:text-slate-100">
                                {group.title}
                              </h3>
                              <span className="text-xs text-slate-500 tabular-nums dark:text-slate-400">
                                ({allItems.length})
                              </span>
                            </div>
                            <p className="text-xs text-slate-500 dark:text-slate-400">
                              {group.subtitle}
                            </p>
                          </div>

                          {group.canRestoreDefaults && (
                            <button
                              type="button"
                              disabled={isBusy}
                              onClick={() =>
                                setConfirmRestore({ field: group.field, title: group.title })
                              }
                              className="inline-flex items-center gap-1.5 rounded-xl border border-kg-lightBorder bg-kg-lightSubtle px-2.5 py-1.5 text-xs font-semibold text-slate-700 transition hover:bg-slate-200/70 disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200 dark:hover:bg-slate-700/70"
                            >
                              <RotateCcw className="h-3.5 w-3.5" />
                              <span>Nạp mặc định</span>
                            </button>
                          )}
                        </div>

                        {/* Quick Add Form */}
                        <form
                          onSubmit={(e) => handleAddRule(e, group)}
                          className="flex flex-wrap items-center gap-2"
                        >
                          <input
                            type="text"
                            value={draftInputs[group.field] ?? ''}
                            onChange={(e) =>
                              setDraftInputs((prev) => ({
                                ...prev,
                                [group.field]: e.target.value,
                              }))
                            }
                            placeholder={group.placeholder}
                            className="min-w-[min(100%,11rem)] flex-1 rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2 text-base text-slate-900 placeholder:text-slate-400 focus:border-kg-accent focus:outline-none focus:ring-2 focus:ring-kg-accent/20 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100 dark:placeholder:text-slate-500 dark:focus:border-kg-accentDark"
                          />
                          <button
                            type="submit"
                            disabled={isBusy}
                            className="inline-flex shrink-0 items-center gap-1.5 rounded-xl bg-kg-accent px-4 py-2.5 text-sm font-semibold text-white shadow-sm transition hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark dark:hover:bg-indigo-500"
                          >
                            {isBusy ? (
                              <Loader2 className="h-4 w-4 animate-spin" />
                            ) : (
                              <Plus className="h-4 w-4" />
                            )}
                            <span>Thêm</span>
                          </button>
                        </form>

                        {/* Chips */}
                        {visibleItems.length === 0 ? (
                          <div className="flex items-center gap-2 rounded-xl border border-dashed border-kg-lightBorder px-3 py-3 text-xs text-slate-500 dark:border-kg-darkBorder dark:text-slate-400">
                            <Globe className="h-4 w-4 shrink-0 opacity-60" />
                            <span>
                              {normalizedSearch
                                ? `Không có mục nào khớp "${searchQuery.trim()}".`
                                : 'Danh sách hiện đang trống.'}
                            </span>
                          </div>
                        ) : (
                          <div className="flex max-h-60 flex-wrap gap-1.5 overflow-y-auto pr-1">
                            {visibleItems.map((item) => (
                              <span
                                key={item}
                                className={`inline-flex max-w-full items-center gap-1 rounded-full border px-2.5 py-1 text-xs font-medium ${getChipStyles(group.chipTone)}`}
                              >
                                <span className="truncate">{item}</span>
                                <button
                                  type="button"
                                  disabled={isBusy}
                                  onClick={() => handleRemoveRule(group.field, item)}
                                  aria-label={`Xóa ${item}`}
                                  className="ml-0.5 rounded-full p-0.5 opacity-70 transition hover:bg-black/10 hover:opacity-100 disabled:opacity-40 dark:hover:bg-white/15"
                                >
                                  <X className="h-3 w-3" />
                                </button>
                              </span>
                            ))}
                          </div>
                        )}
                      </div>
                    );
                  })}
                </div>
              )}
            </section>
          );
        })}
      </main>

      {/* Restore Defaults Confirm Modal */}
      {confirmRestore && (
        <div className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 p-4 backdrop-blur-sm sm:items-center">
          <div className="w-full max-w-sm rounded-3xl border border-kg-lightBorder bg-white p-5 shadow-2xl dark:border-kg-darkBorder dark:bg-kg-darkSurface">
            <h2 className="text-base font-bold">Nạp lại danh sách mặc định?</h2>
            <p className="mt-2 text-sm text-slate-600 dark:text-slate-300">
              Mục <span className="font-semibold">"{confirmRestore.title}"</span> sẽ được đặt lại về
              bộ quy tắc chuẩn mới nhất của KidGuard.
            </p>
            <div className="mt-5 flex items-center justify-end gap-2">
              <button
                type="button"
                disabled={busyField !== null}
                onClick={() => setConfirmRestore(null)}
                className="rounded-xl px-4 py-2 text-sm font-semibold text-slate-600 hover:bg-kg-lightSubtle dark:text-slate-300 dark:hover:bg-kg-darkSubtle"
              >
                Hủy
              </button>
              <button
                type="button"
                disabled={busyField !== null}
                onClick={handleConfirmRestore}
                className="inline-flex items-center gap-2 rounded-xl bg-kg-accent px-4 py-2 text-sm font-semibold text-white transition hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark dark:hover:bg-indigo-500"
              >
                {busyField !== null && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>Nạp mặc định</span>
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
