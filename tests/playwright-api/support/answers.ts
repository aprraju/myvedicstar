/** The parts of the API's answers that the tests read. */
export interface Profile {
  id: string;
  name: string;
  dateOfBirth: string;
  occupation: string | null;
  revision: number;
}

export interface Problem {
  status: number;
  title: string;
  detail?: string;
  errors?: Record<string, string[]>;
  correlationId: string;
}

export interface View {
  profileId: string;
  aggregateRevision: number;
  hasResult: boolean;
  isCurrent: boolean;
  profileRevision: number;
  inputRevision: number;
  currentRevision: { revision: number; status: string; isStale: boolean } | null;
}

export interface Settings {
  defaultTradition: string | null;
  defaultLocationId: string | null;
  revision: number;
  chartStyle: string;
  ayanamsa: string;
  dashaSystem: string;
}

export interface Location {
  locationId: string;
  city: string | null;
  timeZone: string;
}

export interface Report {
  reportId: string;
  status: string;
  revision: number;
  downloadUrl: string | null;
  downloadExpiresAtUtc: string | null;
  failures: { section: string; code: string }[];
}

export interface Comparison {
  profileA: { profileId: string };
  profileB: { profileId: string };
  categories: { code: string; maximum: number; score: number | null; reason: string | null }[];
}
