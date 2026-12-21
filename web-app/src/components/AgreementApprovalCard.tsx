import React from 'react';

export type AgreementProposalType =
  | 'extend_screen_time'
  | 'extend_sleep_time'
  | 'open_one_app';

export interface AgreementProposalItem {
  requestId: string;
  deviceId: string;
  deviceName?: string;
  requestType: AgreementProposalType;
  target?: string;
  note?: string;
  status: 'pending' | 'accepted' | 'rejected';
  createdAt?: Date | null;
}

export type AgreementResolveResult = 'updated' | 'already_resolved';

export function formatAgreementProposalLabel(
  requestType: AgreementProposalType,
  target?: string,
): string {
  if (requestType === 'extend_screen_time') return 'Điều chỉnh hạn mức giờ chơi';
  if (requestType === 'extend_sleep_time') return 'Nới giờ ngủ hôm nay';
  if (requestType === 'open_one_app') {
    return target?.trim() ? `Mở ứng dụng: ${target.trim()}` : 'Mở 1 ứng dụng';
  }
  return 'Đề xuất điều chỉnh';
}

export function computeAgreementOverrideUntil(
  requestType: AgreementProposalType,
  now: Date = new Date(),
): Date {
  if (requestType === 'open_one_app') {
    return new Date(now.getFullYear(), now.getMonth(), now.getDate(), 23, 59, 59);
  }
  return new Date(now.getTime() + 24 * 60 * 60 * 1000);
}

export function buildAgreementAcceptPayload(
  item: AgreementProposalItem,
  acceptedBy: string,
  now: Date = new Date(),
): Record<string, unknown> {
  return {
    status: 'accepted',
    acceptedBy,
    overrideUntil: computeAgreementOverrideUntil(item.requestType, now).toISOString(),
    overrideType: item.requestType,
    overrideTarget: item.target?.trim() ?? '',
  };
}

export function buildAgreementRejectPayload(
  rejectedBy: string,
  rejectMessage = '',
): Record<string, unknown> {
  return {
    status: 'rejected',
    rejectedBy,
    rejectMessage: rejectMessage.trim().slice(0, 200),
  };
}

export function shouldShowAgreementApprovalCard(
  experimentalAgreementMode: boolean | undefined,
  proposals: readonly AgreementProposalItem[],
): boolean {
  return Boolean(experimentalAgreementMode) && proposals.some((p) => p.status === 'pending');
}

interface AgreementApprovalCardProps {
  experimentalAgreementMode?: boolean;
  proposals: readonly AgreementProposalItem[];
  onAccept: (item: AgreementProposalItem) => void;
  onReject: (item: AgreementProposalItem) => void;
}

export const AgreementApprovalCard: React.FC<AgreementApprovalCardProps> = ({
  experimentalAgreementMode,
  proposals,
  onAccept,
  onReject,
}) => {
  if (!shouldShowAgreementApprovalCard(experimentalAgreementMode, proposals)) {
    return null;
  }

  const pending = proposals.filter((p) => p.status === 'pending');

  return (
    <section className="rounded-2xl border border-indigo-400/60 bg-indigo-50/70 p-4 shadow-sm dark:border-indigo-500/40 dark:bg-indigo-950/30">
      <h3 className="mb-2 text-sm font-bold text-indigo-900 dark:text-indigo-200">
        🤝 Đề xuất thỏa thuận
      </h3>
      <div className="space-y-3">
        {pending.map((item) => (
          <div
            key={item.requestId}
            className="rounded-xl bg-white p-3 shadow-sm dark:bg-slate-900/70"
          >
            <p className="text-sm font-bold">{item.deviceName || item.deviceId}</p>
            <p className="text-xs text-slate-600 dark:text-slate-300">
              {formatAgreementProposalLabel(item.requestType, item.target)}
            </p>
            {item.note ? (
              <p className="mt-1 text-xs italic text-slate-500 dark:text-slate-400">
                "{item.note}"
              </p>
            ) : null}
            <div className="mt-2.5 flex flex-wrap gap-2">
              <button
                type="button"
                onClick={() => onAccept(item)}
                className="rounded-lg bg-indigo-600 px-3 py-1.5 text-xs font-semibold text-white"
              >
                Chấp nhận điều chỉnh 24h
              </button>
              <button
                type="button"
                onClick={() => onReject(item)}
                className="rounded-lg border border-slate-300 px-3 py-1.5 text-xs font-semibold dark:border-slate-600"
              >
                Từ chối
              </button>
            </div>
          </div>
        ))}
      </div>
    </section>
  );
};
