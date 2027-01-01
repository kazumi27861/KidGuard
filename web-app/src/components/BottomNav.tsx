import type { ComponentType } from 'react';
import { Home, Settings, Shield } from 'lucide-react';

// Plan B: 3 main tabs (Trang chủ, Bảo vệ, Cài đặt); 'logs' kept in union for legacy URL redirect compatibility.
export type MainTab = 'devices' | 'logs' | 'rules' | 'settings';

interface BottomNavProps {
  activeTab: MainTab;
  onSelectTab: (tab: MainTab) => void;
}

interface NavItem {
  id: 'devices' | 'rules' | 'settings';
  label: string;
  Icon: ComponentType<{ className?: string }>;
}

const NAV_ITEMS: ReadonlyArray<NavItem> = [
  { id: 'devices', label: 'Trang chủ', Icon: Home },
  { id: 'rules', label: 'Bảo vệ', Icon: Shield },
  { id: 'settings', label: 'Cài đặt', Icon: Settings },
];

export function BottomNav({ activeTab, onSelectTab }: BottomNavProps) {
  return (
    <div className="pointer-events-none fixed inset-x-0 bottom-0 z-40 px-4 pt-2 pb-safe">
      <nav
        aria-label="Điều hướng chính"
        className="pointer-events-auto mx-auto mb-3 grid max-w-md grid-cols-3 gap-1 rounded-full border border-kg-lightBorder/90 bg-white/85 p-1.5 shadow-lg shadow-slate-900/10 backdrop-blur-lg dark:border-kg-darkBorder/90 dark:bg-kg-darkSurface/85 dark:shadow-black/40"
      >
        {NAV_ITEMS.map(({ id, label, Icon }) => {
          const isActive = activeTab === id || (id === 'rules' && activeTab === 'logs');
          return (
            <button
              key={id}
              type="button"
              onClick={() => onSelectTab(id)}
              aria-current={isActive ? 'page' : undefined}
              className={`flex min-w-0 flex-col items-center justify-center gap-0.5 rounded-full px-1.5 py-2 text-xs font-semibold transition-all duration-150 sm:px-2 ${
                isActive
                  ? 'bg-kg-accent text-white shadow-sm shadow-indigo-500/30 dark:bg-kg-accentDark'
                  : 'text-slate-500 hover:bg-kg-lightSubtle/80 hover:text-slate-900 dark:text-slate-400 dark:hover:bg-kg-darkSubtle/80 dark:hover:text-white'
              }`}
            >
              <Icon className="h-4 w-4 shrink-0" />
              <span className="max-w-full truncate">{label}</span>
            </button>
          );
        })}
      </nav>
    </div>
  );
}
