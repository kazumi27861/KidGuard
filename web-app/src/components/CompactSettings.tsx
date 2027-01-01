import { type ReactNode } from 'react';
import { Check, ChevronRight, Loader2, X } from 'lucide-react';

export function CompactSectionHeader({
  title,
  trailing,
}: {
  title: string;
  trailing?: ReactNode;
}) {
  return (
    <div className="flex items-center justify-between gap-2 px-1 pb-1.5 pt-2">
      <h2 className="text-xs font-semibold text-slate-500 dark:text-slate-400">{title}</h2>
      {trailing}
    </div>
  );
}

export function SettingsGroup({
  children,
  className = '',
}: {
  children: ReactNode;
  className?: string;
}) {
  return (
    <div
      className={`overflow-hidden rounded-2xl border border-kg-lightBorder/80 bg-white divide-y divide-kg-lightBorder/70 dark:border-kg-darkBorder/80 dark:bg-kg-darkSurface dark:divide-kg-darkBorder/70 ${className}`}
    >
      {children}
    </div>
  );
}

export function SettingsRow({
  icon,
  title,
  subtitle,
  value,
  valueClassName = '',
  titleClassName = '',
  showChevron = true,
  onClick,
  disabled = false,
}: {
  icon: ReactNode;
  title: string;
  subtitle?: string;
  value?: string;
  valueClassName?: string;
  titleClassName?: string;
  showChevron?: boolean;
  onClick?: () => void;
  disabled?: boolean;
}) {
  const interactive = Boolean(onClick) && !disabled;
  const Wrapper = interactive ? 'button' : 'div';
  return (
    <Wrapper
      {...(interactive
        ? { type: 'button' as const, onClick }
        : {})}
      className={`flex min-h-[54px] w-full min-w-0 items-center gap-3.5 px-4 py-2.5 text-left transition ${
        interactive
          ? 'hover:bg-slate-50 active:bg-slate-100 dark:hover:bg-slate-800/50 dark:active:bg-slate-800/80'
          : ''
      } ${disabled ? 'opacity-60' : ''}`}
    >
      <span className="flex h-5 w-5 shrink-0 items-center justify-center text-kg-accent dark:text-kg-accentDark">
        {icon}
      </span>
      <span className="min-w-0 flex-1">
        <span
          className={`block break-words text-[15px] font-medium text-slate-900 dark:text-slate-100 ${titleClassName}`}
        >
          {title}
        </span>
        {subtitle && (
          <span className="block break-words text-xs text-slate-500 dark:text-slate-400">
            {subtitle}
          </span>
        )}
      </span>
      {value && (
        <span
          className={`max-w-[46%] shrink-0 break-words text-right text-[13px] font-medium text-slate-500 dark:text-slate-400 ${valueClassName}`}
        >
          {value}
        </span>
      )}
      {showChevron && interactive && (
        <ChevronRight className="h-4 w-4 shrink-0 text-slate-400" />
      )}
    </Wrapper>
  );
}

export function SettingsSwitchRow({
  icon,
  title,
  subtitle,
  checked,
  busy = false,
  disabled = false,
  onChange,
}: {
  icon?: ReactNode;
  title: string;
  subtitle?: string;
  checked: boolean;
  busy?: boolean;
  disabled?: boolean;
  onChange: (next: boolean) => void;
}) {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={checked}
      aria-label={title}
      disabled={busy || disabled}
      onClick={() => onChange(!checked)}
      className="flex min-h-[54px] w-full min-w-0 items-center gap-3.5 px-4 py-2.5 text-left transition hover:bg-slate-50 disabled:opacity-60 dark:hover:bg-slate-800/50"
    >
      {icon && (
        <span className="flex h-5 w-5 shrink-0 items-center justify-center text-kg-accent dark:text-kg-accentDark">
          {icon}
        </span>
      )}
      <span className="min-w-0 flex-1">
        <span className="block break-words text-[15px] font-medium text-slate-900 dark:text-slate-100">
          {title}
        </span>
        {subtitle && (
          <span className="block break-words text-xs text-slate-500 dark:text-slate-400">
            {subtitle}
          </span>
        )}
      </span>
      {busy ? (
        <Loader2 className="h-5 w-5 shrink-0 animate-spin text-kg-accent dark:text-kg-accentDark" />
      ) : (
        <span
          className={`relative inline-flex h-6 w-11 shrink-0 items-center rounded-full transition-colors ${
            checked ? 'bg-kg-accent dark:bg-kg-accentDark' : 'bg-slate-300 dark:bg-slate-600'
          }`}
        >
          <span
            className={`inline-block h-4 w-4 transform rounded-full bg-white shadow transition-transform ${
              checked ? 'translate-x-6' : 'translate-x-1'
            }`}
          />
        </span>
      )}
    </button>
  );
}

export interface SelectionOption<T extends string> {
  value: T;
  label: string;
  subtitle?: string;
}

export function SelectionSheet<T extends string>({
  open,
  title,
  subtitle,
  options,
  value,
  onSelect,
  onClose,
  footer,
}: {
  open: boolean;
  title: string;
  subtitle?: string;
  options?: ReadonlyArray<SelectionOption<T>>;
  value?: T;
  onSelect?: (next: T) => void;
  onClose: () => void;
  footer?: ReactNode;
}) {
  if (!open) return null;
  return (
    <div
      className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 p-3 backdrop-blur-sm sm:items-center sm:p-4"
      onClick={onClose}
    >
      <div
        role="dialog"
        aria-modal="true"
        aria-label={title}
        onClick={(e) => e.stopPropagation()}
        className="max-h-[85vh] w-full max-w-md overflow-y-auto rounded-3xl border border-kg-lightBorder bg-kg-lightBg p-4 pb-safe shadow-2xl dark:border-kg-darkBorder dark:bg-kg-darkBg"
      >
        <div className="mb-3 flex items-start justify-between gap-3">
          <div className="min-w-0">
            <h2 className="break-words text-base font-bold text-slate-900 dark:text-white">
              {title}
            </h2>
            {subtitle && (
              <p className="mt-0.5 break-words text-xs text-slate-500 dark:text-slate-400">
                {subtitle}
              </p>
            )}
          </div>
          <button
            type="button"
            onClick={onClose}
            aria-label="Đóng"
            className="shrink-0 rounded-full p-1.5 text-slate-500 hover:bg-slate-200/70 dark:text-slate-400 dark:hover:bg-slate-800"
          >
            <X className="h-5 w-5" />
          </button>
        </div>

        {options && options.length > 0 && onSelect && (
          <SettingsGroup>
            {options.map((opt) => {
              const active = opt.value === value;
              return (
                <button
                  key={opt.value}
                  type="button"
                  onClick={() => onSelect(opt.value)}
                  className="flex min-h-[54px] w-full items-center justify-between gap-3 px-4 py-2.5 text-left transition hover:bg-slate-50 dark:hover:bg-slate-800/50"
                >
                  <span className="min-w-0 flex-1">
                    <span
                      className={`block break-words text-[15px] ${
                        active
                          ? 'font-bold text-kg-accent dark:text-kg-accentDark'
                          : 'font-medium text-slate-900 dark:text-slate-100'
                      }`}
                    >
                      {opt.label}
                    </span>
                    {opt.subtitle && (
                      <span className="block break-words text-xs text-slate-500 dark:text-slate-400">
                        {opt.subtitle}
                      </span>
                    )}
                  </span>
                  {active && (
                    <Check className="h-5 w-5 shrink-0 text-kg-accent dark:text-kg-accentDark" />
                  )}
                </button>
              );
            })}
          </SettingsGroup>
        )}

        {footer && <div className="mt-3">{footer}</div>}
      </div>
    </div>
  );
}

export interface AdaptiveTabItem<T extends string> {
  key: T;
  label: string;
  icon: ReactNode;
}

/**
 * Fixed 4-tab bar (icon above label) that NEVER scrolls horizontally.
 * Uses a 4×1 grid on standard widths and auto-switches to 2×2 on narrow screens or large font scales.
 */
export function AdaptiveFourTabBar<T extends string>({
  items,
  selectedKey,
  onSelect,
}: {
  items: ReadonlyArray<AdaptiveTabItem<T>>;
  selectedKey: T;
  onSelect: (key: T) => void;
}) {
  return (
    <div
      role="tablist"
      className="grid grid-cols-[repeat(auto-fit,minmax(min(100%,4.6rem),1fr))] gap-1 rounded-2xl border border-kg-lightBorder/80 bg-white p-1 dark:border-kg-darkBorder/80 dark:bg-kg-darkSurface"
    >
      {items.map((item) => {
        const active = item.key === selectedKey;
        return (
          <button
            key={item.key}
            type="button"
            role="tab"
            aria-selected={active}
            onClick={() => onSelect(item.key)}
            className={`flex min-h-[52px] min-w-0 flex-col items-center justify-center gap-1 rounded-xl px-1 py-1.5 text-center transition ${
              active
                ? 'bg-kg-accent text-white shadow-sm dark:bg-kg-accentDark'
                : 'text-slate-600 hover:bg-slate-100 dark:text-slate-300 dark:hover:bg-slate-800/70'
            }`}
          >
            <span className="shrink-0">{item.icon}</span>
            <span className="max-w-full break-words text-[12px] font-semibold leading-tight">
              {item.label}
            </span>
          </button>
        );
      })}
    </div>
  );
}
