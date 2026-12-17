import type { ComponentType } from 'react';
import { Monitor, Settings, Shield, SlidersHorizontal } from 'lucide-react';

export type MainTab = 'devices' | 'logs' | 'rules' | 'settings';

interface BottomNavProps {
  activeTab: MainTab;
  onSelectTab: (tab: MainTab) => void;
}

interface NavItem {
  id: MainTab;
  label: string;
  Icon: ComponentType<{ className?: string }>;
}

const NAV_ITEMS: ReadonlyArray<NavItem> = [
  { id: 'devices', label: 'Tổng quan', Icon: Monitor },
  { id: 'logs', label: 'Lịch sử', Icon: Shield },
  { id: 'rules', label: 'Quy tắc', Icon: SlidersHorizontal },
  { id: 'settings', label: 'Cài đặt', Icon: Settings },
];

export function BottomNav({ activeTab, onSelectTab }: BottomNavProps) {
  return (
    <div className="pointer-events-none fixed inset-x-0 bottom-0 z-40 px-4 pt-2 pb-safe">
      <nav
        aria-label="Điều hướng chính"
        className="pointer-events-auto mx-auto mb-3 grid max-w-md grid-cols-4 gap-1 rounded-full border border-kg-lightBorder/90 bg-white/85 p-1.5 shadow-lg shadow-slate-900/10 backdrop-blur-lg dark:border-kg-darkBorder/90 dark:bg-kg-darkSurface/85 dark:shadow-black/40"
      >
        {NAV_ITEMS.map(({ id, label, Icon }) => {
          const isActive = activeTab === id;
          return (
            <button
              key={id}
              type="button"
              onClick={() => onSelectTab(id)}
              aria-current={isActive ? 'page' : undefined}
              className={`flex flex-col items-center justify-center gap-0.5 rounded-full px-2 py-2 text-[11px] font-semibold transition-all duration-150 ${
                isActive
                  ? 'bg-kg-accent text-white shadow-sm shadow-indigo-500/30 dark:bg-kg-accentDark'
                  : 'text-slate-500 hover:bg-kg-lightSubtle/80 hover:text-slate-900 dark:text-slate-400 dark:hover:bg-kg-darkSubtle/80 dark:hover:text-white'
              }`}
            >
              <Icon className="h-4 w-4 shrink-0" />
              <span className="truncate">{label}</span>
            </button>
          );
        })}
      </nav>
    </div>
  );
}
