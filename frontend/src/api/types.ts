export interface UserProfile {
  id: number;
  email: string;
  roles: string[];
  /** Uloga u kojoj sesija radi; token nosi samo nju. */
  activeRole: string | null;
  employeeId: number | null;
  employeeFullName: string | null;
  employeeFirstName: string | null;
  employeeLastName: string | null;
  employeeAvatarUrl: string | null;
  emailNotificationsEnabled: boolean;
}

export interface AuthResponse {
  accessToken: string;
  user: UserProfile;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface EvaluationBucketCounts {
  planning: number;
  unrated: number;
  returned: number;
  submitted: number;
  approved: number;
  pending: number;
  goalsComplete: number;
  goalsPending: number;
}

export interface Employee {
  id: number;
  /** Šalje se nazad uz izmenu; izmena sa zastarele kopije se odbija. */
  version: number;
  firstName: string;
  lastName: string;
  fullName: string;
  organizationUnitId: number;
  organizationUnitName: string;
  jobPositionId: number;
  jobPositionName: string;
  educationLevelId: number | null;
  educationLevelName: string | null;
  evaluatorEmployeeId: number | null;
  evaluatorFullName: string | null;
  userId: number | null;
  isActive: boolean;
  hiredAt: string | null;
  avatarUrl: string | null;
}

export interface EvaluationSummary {
  id: number;
  employeeId: number;
  employeeFullName: string;
  organizationUnitName: string;
  evaluatorEmployeeId: number;
  evaluatorFullName: string;
  controllerEmployeeId: number | null;
  controllerFullName: string | null;
  year: number;
  quarter: number;
  status: string;
  overallAverage: number | null;
  descriptiveRatingName: string | null;
  submittedAt: string | null;
  approvedAt: string | null;
  version: number;
  goalCount?: number;
  goalsPlanningComplete?: boolean;
  hasIncompleteRatings?: boolean;
  controllerComment?: string | null;
  controllerViewedAt?: string | null;
  conditionsFulfilled?: boolean;
  excludedFromCompensation?: boolean;
}

export interface EvaluationDetail extends EvaluationSummary {
  goalsAverage: number | null;
  measuresAverage: number | null;
  descriptiveRatingId: number | null;
  conversationAt: string | null;
  reviewedAt: string | null;
  evaluatorComment: string | null;
  conditionsNotMetComment?: string | null;
  controllerComment: string | null;
  rejectionReason: string | null;
  goals: EvaluationGoal[];
  measures: EvaluationMeasure[];
  criteria: EvaluationCriterion[];
  conditions: EvaluationCondition[];
  training: EvaluationTraining | null;
}

export interface EvaluationStatusHistoryEntry {
  id: number;
  fromStatus: string | null;
  toStatus: string;
  changedByUserId: number;
  /** Uloga u kojoj je korisnik radio kada je promenio status. */
  changedByRoleCode: string | null;
  comment: string | null;
  changedAt: string;
}

/** Ocena stavke u istoriji; vrednost 0 znači da stavka još nije ocenjena. */
export interface EvaluationContentRating {
  value: number;
  label: string;
}

/** Sve što ocenjivač unosi u ocenu, kako je zapisano u istoriji. */
export interface EvaluationContent {
  conversationAt: string | null;
  evaluatorComment: string | null;
  conditionsFulfilled: boolean;
  conditionsNotMetComment: string | null;
  goals: Array<{
    description: string;
    weight: number | null;
    rating: EvaluationContentRating;
    comment: string | null;
  }>;
  conditions: string[];
  criteria: string[];
  measures: Array<{
    measureTypeId: number;
    code: string;
    name: string;
    rating: EvaluationContentRating;
    comment: string | null;
  }>;
  training: {
    trainingDescription: string | null;
    knowledgeDescription: string | null;
    developmentDescription: string | null;
    evaluatorComment: string | null;
  };
  goalsAverage: number | null;
  measuresAverage: number | null;
  overallAverage: number | null;
  descriptiveRatingName: string | null;
}

/** Jedna verzija ocene, samo za čitanje. */
/** Kada je ocena kreirana i sve njene sačuvane verzije, najnovija prva. */
export interface EvaluationHistory {
  createdAt: string;
  versions: EvaluationSnapshot[];
}

export interface EvaluationSnapshot {
  id: number;
  /** Redni broj verzije, od 1. */
  number: number;
  savedAt: string;
  savedByName: string | null;
  status: string;
  /** Šta se sa ocenom dešavalo dok je imala ovaj sadržaj, od najstarijeg. */
  statusChanges: EvaluationStatusHistoryEntry[];
  content: EvaluationContent;
}

export interface EvaluationGoal {
  id: number;
  description: string;
  ratingLevelId: number;
  ratingLevelValue: number;
  ratingLevelLabel: string;
  comment: string | null;
  weight: number | null;
  sortOrder: number;
}

export interface EvaluationMeasure {
  id: number;
  measureTypeId: number;
  measureTypeName: string;
  measureTypeCode: string;
  ratingComment: string | null;
  ratingLevelId: number;
  ratingLevelValue: number;
  ratingLevelLabel: string;
  sortOrder: number;
}

export interface EvaluationCriterion {
  id: number;
  description: string;
  sortOrder: number;
}

export interface EvaluationCondition {
  id: number;
  description: string;
  sortOrder: number;
}

export interface EvaluationTraining {
  id: number;
  trainingDescription: string | null;
  knowledgeDescription: string | null;
  developmentDescription: string | null;
  evaluatorComment: string | null;
}

export interface RatingLevel {
  id: number;
  value: number;
  label: string;
  description: string;
}

export interface MeasureType {
  id: number;
  code: string;
  name: string;
  description?: string | null;
  sortOrder: number;
}

export interface OrganizationUnit {
  id: number;
  /** Šalje se nazad uz izmenu; izmena sa zastarele kopije se odbija. */
  version: number;
  name: string;
  code: string | null;
  isActive: boolean;
}

export interface CompensationParameters {
  id: number;
  /** Šalje se nazad uz izmenu; izmena sa zastarele kopije se odbija. */
  version: number;
  organizationUnitId: number;
  organizationUnitName: string;
  year: number;
  monetaryPool: number;
  currency: string;
  acceptablePerformanceRating: number;
  dependencyWeight: number;
  exponent: number;
  allowNegativeVariable: boolean;
  isActive: boolean;
}

export interface CompensationCalculationStatus {
  parametersId: number;
  totalResults: number;
  finalizedResults: number;
  isFinalized: boolean;
  lastCalculatedAt: string | null;
}

export interface CompensationResult {
  id: number;
  employeeId: number;
  employeeFullName: string;
  organizationUnitName: string;
  parametersId: number;
  year: number;
  overallAverage: number;
  fixedSalary: number;
  compensationPercent: number;
  netCompensation: number;
  quarterlyCompensation: number;
  monthlyCompensation: number;
  isFinal: boolean;
  calculatedAt: string;
}

export type CompensationAnalyticsChartType =
  | 'shareDistribution'
  | 'shareByEmployee'
  | 'netDistribution'
  | 'netByEmployee'
  | 'monthlyByEmployee';

export interface CompensationAnalyticsBucket {
  label: string;
  count: number;
}

export interface CompensationAnalyticsSeriesPoint {
  label: string;
  value: number;
}

export interface CompensationAnalytics {
  chartType: CompensationAnalyticsChartType;
  year: number;
  currency: string;
  organizationUnitName: string | null;
  organizationUnitKey?: string | null;
  valueFormat: 'count' | 'percent' | 'currency';
  buckets: CompensationAnalyticsBucket[];
  series: CompensationAnalyticsSeriesPoint[];
}

export interface JobPosition {
  id: number;
  /** Šalje se nazad uz izmenu; izmena sa zastarele kopije se odbija. */
  version: number;
  name: string;
  sortOrder: number;
  isActive: boolean;
}

export interface EducationLevel {
  id: number;
  /** Šalje se nazad uz izmenu; izmena sa zastarele kopije se odbija. */
  version: number;
  name: string;
  sortOrder: number;
  isActive: boolean;
}

export interface DescriptiveRating {
  id: number;
  /** Šalje se nazad uz izmenu; izmena sa zastarele kopije se odbija. */
  version: number;
  code: string;
  name: string;
  minAverage: number | null;
  maxAverage: number | null;
  sortOrder: number;
  isActive: boolean;
  recommendedShare: number;
}

export interface EvaluatorSettings {
  employeeId: number;
  /** Šalje se nazad uz izmenu; izmena sa zastarele kopije se odbija. */
  version: number;
  employeeFullName: string;
  /** Null kada ocenjivač nema kontrolora i njegove ocene se ne kontrolišu. */
  controllerEmployeeId: number | null;
  controllerFullName: string | null;
}

export interface EmployeeQuarterBenchmark {
  evaluationId: number;
  year: number;
  quarter: number;
  status: string;
  employeeAverage: number | null;
  organizationUnitAverage: number | null;
  jobPositionAverage: number | null;
  hasIncompleteRatings: boolean;
  descriptiveRatingName: string | null;
}

export interface EmployeeEvaluationBenchmarks {
  employee: Employee;
  quarters: EmployeeQuarterBenchmark[];
}

export interface DescriptiveRatingDistributionItem {
  descriptiveRatingId: number;
  code: string;
  name: string;
  count: number;
  percentage: number;
  sortOrder: number;
}

export interface EvaluationStatusCount {
  status: string;
  count: number;
}

export interface DescriptiveRatingComparisonItem {
  descriptiveRatingId: number;
  code: string;
  name: string;
  /** Ocene prošle godine sa ovom opisnom ocenom, po statusu. */
  previousYearCountsByStatus: EvaluationStatusCount[];
  /** Ocene ove godine sa ovom opisnom ocenom, po statusu. */
  thisYearCountsByStatus: EvaluationStatusCount[];
  /** Preporučeni udeo, u procentima; isti za obe godine. */
  recommendedPercentage: number;
  sortOrder: number;
}

export interface EvaluatorPeriodStats {
  average: number | null;
  median: number | null;
  variance: number | null;
}

export interface OverallStatsComparison {
  selectedYear: EvaluatorPeriodStats;
  allYears: EvaluatorPeriodStats;
}

export interface ControllerEvaluatorSummary {
  employeeId: number;
  employeeFullName: string;
  organizationUnitName: string;
  jobPositionName: string;
  avatarUrl: string | null;
  subordinateCount: number;
}

export interface AdminUser {
  id: number;
  /** Šalje se nazad uz izmenu; izmena sa zastarele kopije se odbija. */
  version: number;
  email: string;
  roles: string[];
  isActive: boolean;
  employeeId: number | null;
  employeeFullName: string | null;
}

export interface EmployeeSalary {
  id: number;
  /** Šalje se nazad uz izmenu; izmena sa zastarele kopije se odbija. */
  version: number;
  employeeId: number;
  employeeFullName: string;
  organizationUnitName: string;
  /** Mesečna fiksna zarada. */
  salary: number;
  currency: string;
  effectiveFrom: string;
  effectiveTo: string | null;
  isCurrent: boolean;
  updatedAt: string;
  /** Posle ispravke: godine čiji obračun varijabile treba ponoviti. */
  compensationYearsToRecalculate?: number[];
  /** Posle ispravke: godine čiji je obračun već konačan. */
  finalizedCompensationYears?: number[];
}

export interface EmployeeSalaryOption {
  employeeId: number;
  fullName: string;
  organizationUnitName: string;
}

export interface EvaluatorAnalytics {
  evaluatorEmployeeId?: number;
  evaluatorFullName?: string;
  year: number;
  previousYear: number;
  subordinateCount: number;
  ratedEvaluationsThisYear: number;
  distributionThisYear: DescriptiveRatingDistributionItem[];
  ratingComparison: DescriptiveRatingComparisonItem[];
  overallStats: OverallStatsComparison;
}
