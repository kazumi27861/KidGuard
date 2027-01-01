import type { ConnectionMode } from '../types/models';

export class FirestorePathProvider {
  private _connectionMode: ConnectionMode = 'self_hosted';
  private _familyUid: string | null = null;

  configure(mode: ConnectionMode, familyUid: string | null): void {
    this._connectionMode = mode;
    const trimmed = familyUid?.trim() ?? '';
    this._familyUid = trimmed.length > 0 ? trimmed : null;
  }

  get connectionMode(): ConnectionMode {
    return this._connectionMode;
  }

  get familyUid(): string | null {
    return this._familyUid;
  }

  get isCloudShared(): boolean {
    return this._connectionMode === 'cloud_shared' && this._familyUid !== null;
  }

  get globalConfigDocPath(): string {
    return this.isCloudShared ? `families/${this._familyUid}/config/global` : 'config/global';
  }

  get devicesCollectionPath(): string {
    return this.isCloudShared ? `families/${this._familyUid}/devices` : 'devices';
  }

  get blockedLogsCollectionPath(): string {
    return this.isCloudShared ? `families/${this._familyUid}/blocked_logs` : 'blocked_logs';
  }

  deviceDocPath(deviceId: string): string {
    return `${this.devicesCollectionPath}/${deviceId}`;
  }

  deviceCommandsCollectionPath(deviceId: string): string {
    return `${this.deviceDocPath(deviceId)}/commands`;
  }

  deviceDailyStatsCollectionPath(deviceId: string): string {
    return `${this.deviceDocPath(deviceId)}/dailyStats`;
  }

  deviceDailyStatDocPath(deviceId: string, dateKey: string): string {
    return `${this.deviceDailyStatsCollectionPath(deviceId)}/${dateKey}`;
  }
}

export const firestorePathProvider = new FirestorePathProvider();
