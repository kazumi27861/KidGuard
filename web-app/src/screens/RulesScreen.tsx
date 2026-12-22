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

import { firestoreService } from '../services/firestoreService';
import type { GlobalConfig, RuleFieldKey } from '../types/models';
import { BLOCKED_SERVICE_CATALOG } from '../utils/defaults';
import { formatFirebaseError } from '../utils/firebaseErrorFormatter';

interface RulesScreenProps {
  globalConfig: GlobalConfig;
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

type RulesSheetKey = 'quick' | 'web' | 'apps';

const RULES_SHEETS: ReadonlyArray<{ key: RulesSheetKey; label: string }> = [
  { key: 'quick', label: 'Chặn nhanh' },
  { key: 'web', label: 'Từ khóa lọc web' },
  { key: 'apps', label: 'Ứng dụng & Học tập' },
];

const WEB_SECTION_IDS = new Set([
  'blockedDomainKeywords',
  'blockedTitleKeywords',
  'whitelistDomainKeywords',
  'whitelistTitleKeywords',
  'educationalYoutubeKeywords',
]);

export function RulesScreen({ globalConfig, onShowToast }: RulesScreenProps) {
  const [activeSheet, setActiveSheet] = useState<RulesSheetKey>('quick');
  const [searchQuery, setSearchQuery] = useState('');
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

  const totalRuleCount =
    globalConfig.blockedDomainKeywords.length +
    globalConfig.blockedTitleKeywords.length +
    globalConfig.whitelistDomainKeywords.length +
    globalConfig.whitelistTitleKeywords.length +
    globalConfig.educationalYoutubeKeywords.length +
    globalConfig.customBlockedDomains.length +
    globalConfig.monitoredGames.length +
    globalConfig.monitoredWebKeywords.length +
    globalConfig.alwaysAllowedApps.length +
    globalConfig.examAllowedDomains.length +
    globalConfig.blockedServices.length;

  return (
    <div className="min-h-screen bg-kg-lightBg pb-28 text-slate-900 dark:bg-kg-darkBg dark:text-slate-100">
      {/* Sticky Top AppBar + Search */}
      <header className="sticky top-0 z-30 border-b border-kg-lightBorder bg-white/95 backdrop-blur-md pt-safe dark:border-kg-darkBorder dark:bg-kg-darkSurface/95">
        <div className="mx-auto max-w-2xl space-y-3 px-4 py-3">
          <div className="flex items-center justify-between gap-3">
            <div className="flex min-w-0 items-center gap-3">
              <div className="hero-gradient flex h-10 w-10 shrink-0 items-center justify-center rounded-xl text-white shadow-sm">
                <Shield className="h-5 w-5" />
              </div>
              <div className="min-w-0">
                <h1 className="truncate text-lg font-bold tracking-tight">Bộ lọc & Quy tắc</h1>
                <p className="text-xs text-slate-500 tabular-nums dark:text-slate-400">
                  Đồng bộ thời gian thực • {totalRuleCount} quy tắc đang hoạt động
                </p>
              </div>
            </div>
          </div>

          {/* Horizontal Sheet Tabs (History-style pills) */}
          <div className="flex gap-2 overflow-x-auto pb-0.5 [-ms-overflow-style:none] [scrollbar-width:none] [&::-webkit-scrollbar]:hidden">
            {RULES_SHEETS.map((sheet) => {
              const active = activeSheet === sheet.key;
              return (
                <button
                  key={sheet.key}
                  type="button"
                  onClick={() => setActiveSheet(sheet.key)}
                  className={`shrink-0 rounded-full px-3.5 py-1.5 text-xs font-semibold transition ${
                    active
                      ? 'bg-kg-accent text-white shadow-sm dark:bg-kg-accentDark'
                      : 'border border-kg-lightBorder bg-kg-lightSubtle text-slate-700 hover:bg-slate-200/70 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-300 dark:hover:bg-slate-700/70'
                  }`}
                >
                  {sheet.label}
                </button>
              );
            })}
          </div>

          {activeSheet !== 'quick' && (
            <div className="relative">
              <Search className="pointer-events-none absolute left-3.5 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
              <input
                type="search"
                value={searchQuery}
                onChange={(e) => setSearchQuery(e.target.value)}
                placeholder="Tìm nhanh từ khóa, tên miền, game PC..."
                className="w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg py-2.5 pl-10 pr-10 text-base text-slate-900 placeholder:text-slate-400 focus:border-kg-accent focus:outline-none focus:ring-2 focus:ring-kg-accent/20 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100 dark:placeholder:text-slate-500 dark:focus:border-kg-accentDark"
              />
              {searchQuery && (
                <button
                  type="button"
                  onClick={() => setSearchQuery('')}
                  aria-label="Xóa tìm kiếm"
                  className="absolute right-2.5 top-1/2 -translate-y-1/2 rounded-lg p-1 text-slate-400 hover:bg-slate-200/70 hover:text-slate-700 dark:hover:bg-slate-700 dark:hover:text-slate-200"
                >
                  <X className="h-4 w-4" />
                </button>
              )}
            </div>
          )}
        </div>
      </header>

      <main key={activeSheet} className="kg-tab-enter mx-auto max-w-2xl space-y-3.5 px-4 pt-4">
        {/* Sheet 1: Top 1-Tap Quick Service Block Grid (7 Services) */}
        {activeSheet === 'quick' && (
        <section className="rounded-2xl border border-kg-lightBorder bg-white p-4 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
          <div className="mb-3 flex items-center justify-between gap-2">
            <div className="flex items-center gap-2.5">
              <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-rose-50 text-rose-600 dark:bg-rose-500/15 dark:text-rose-400">
                <ShieldBan className="h-5 w-5" />
              </div>
              <div>
                <h2 className="text-sm font-bold sm:text-base">
                  Chặn nhanh theo Dịch vụ (1 chạm)
                </h2>
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  Bật để chặn toàn bộ tên miền & CDN của dịch vụ trên tất cả PC
                </p>
              </div>
            </div>
            <span className="shrink-0 rounded-full bg-rose-50 px-2.5 py-0.5 text-xs font-bold text-rose-700 tabular-nums dark:bg-rose-500/15 dark:text-rose-300">
              {globalConfig.blockedServices.length}/{BLOCKED_SERVICE_CATALOG.length}
            </span>
          </div>

          <div className="grid grid-cols-2 gap-2.5">
            {BLOCKED_SERVICE_CATALOG.map((service) => {
              const isBlocked = globalConfig.blockedServices.includes(service.id);
              const isBusy = busyServiceId === service.id;
              return (
                <button
                  key={service.id}
                  type="button"
                  role="switch"
                  aria-checked={isBlocked}
                  disabled={isBusy}
                  onClick={() => void handleToggleService(service.id, service.label, !isBlocked)}
                  className={`flex flex-col gap-1.5 rounded-2xl border p-3 text-left transition disabled:opacity-60 ${
                    isBlocked
                      ? 'border-rose-300 bg-rose-50/90 text-rose-900 shadow-sm dark:border-rose-500/50 dark:bg-rose-500/15 dark:text-rose-100'
                      : 'border-kg-lightBorder bg-kg-lightBg/80 text-slate-800 hover:border-indigo-300 dark:border-kg-darkBorder dark:bg-kg-darkSubtle/60 dark:text-slate-100'
                  }`}
                >
                  <div className="flex w-full items-center justify-between gap-2">
                    <p className="text-sm font-bold leading-snug">{service.label}</p>
                    <span
                      className={`relative inline-flex h-6 w-10 shrink-0 items-center rounded-full transition-colors ${
                        isBlocked ? 'bg-rose-600' : 'bg-slate-300 dark:bg-slate-600'
                      }`}
                    >
                      <span
                        className={`inline-block h-4 w-4 transform rounded-full bg-white shadow transition-transform ${
                          isBlocked ? 'translate-x-5' : 'translate-x-1'
                        }`}
                      />
                    </span>
                  </div>
                  <p className="text-xs leading-snug text-slate-500 dark:text-slate-400">
                    {isBlocked ? 'Đang chặn' : service.subtitle}
                  </p>
                </button>
              );
            })}
          </div>
        </section>
        )}

        {activeSheet !== 'quick' &&
          RULE_SECTIONS.filter((section) =>
            activeSheet === 'web'
              ? WEB_SECTION_IDS.has(section.id)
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
                          className="flex items-center gap-2"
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
                            className="min-w-0 flex-1 rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2 text-base text-slate-900 placeholder:text-slate-400 focus:border-kg-accent focus:outline-none focus:ring-2 focus:ring-kg-accent/20 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-slate-100 dark:placeholder:text-slate-500 dark:focus:border-kg-accentDark"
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
