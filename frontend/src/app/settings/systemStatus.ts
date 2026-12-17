import { apiRequest } from '../api/client';

const domains = ['Database', 'Artwork', 'Integrity', 'Https', 'Expiration', 'Lifecycle'];
const categories = [
  'DatabaseAvailability', 'ArtworkAvailability', 'ArtworkPermissions', 'ArtworkSafety', 'Capacity', 'CapacityEvidence',
  'Pairing', 'Schema', 'Initialization', 'Release', 'Deployment', 'HttpsEligibility', 'CertificateExpiry', 'Renewal',
  'MissingEvidence', 'StaleEvidence', 'CheckTimeout', 'ProviderFailure', 'Selection', 'Clock', 'Authorization', 'LifecycleFailure',
];

export type Incident = {
  occurrenceId: string;
  revision: number;
  domain: string;
  category: string;
  severity: 'Warning' | 'Urgent' | 'Critical' | 'Unavailable' | 'Blocking';
  evidence: string;
  firstDetectedUtc: string;
  lastObservedUtc: string;
  acknowledgedUtc: string | null;
  recoveredUtc: string | null;
  guidance: string;
};

type Report = { availability: 'Available' | 'Warning'; active: Incident[]; recent: Incident[] };

function valid(item: Incident, recovered: boolean) {
  return typeof item.occurrenceId === 'string' && Number.isInteger(item.revision) && item.revision > 0
    && domains.includes(item.domain) && categories.includes(item.category) && item.guidance === `Review${item.domain}`
    && ['Warning', 'Urgent', 'Critical', 'Unavailable', 'Blocking'].includes(item.severity)
    && (recovered ? item.evidence === 'Recovered' && item.recoveredUtc !== null
      : ['Confirmed', 'Unverified', 'AwaitingRecovery', 'InterventionRequired'].includes(item.evidence) && item.recoveredUtc === null)
    && [item.firstDetectedUtc, item.lastObservedUtc, item.acknowledgedUtc, item.recoveredUtc]
      .every(value => value === null || (typeof value === 'string' && Number.isFinite(Date.parse(value))));
}

const path = '/api/system-status';

export async function readStatus() {
  const report = await apiRequest<Report>(path, 'GET');
  if (!['Available', 'Warning'].includes(report.availability)
    || !report.active.every(item => valid(item, false)) || !report.recent.every(item => valid(item, true))) {
    throw new Error('Invalid system status');
  }
  return report;
}

export function acknowledge({ occurrenceId, revision }: Incident) {
  return apiRequest<void>(`${path}/acknowledge`, 'POST', { occurrenceId, revision });
}
