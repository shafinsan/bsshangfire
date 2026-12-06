export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface JobScheduleDto {
  jobKey: string;
  displayName: string;
  serviceShortName: string;
  cronExpression: string;
  triggerDaysCsv?: string | null;
  runOnMonthEnd: boolean;
  isEnabled: boolean;
  timeZoneId: string;
  lastRunAt?: string | null;
  lastStatus?: string | null;
  lastSummary?: string | null;
}

export interface JobExecutionDto {
  executionId: number;
  jobKey: string;
  triggerSource: string;
  status: string;
  startedAt: string;
  completedAt?: string | null;
  totalProcessed: number;
  successCount: number;
  failedCount: number;
  skippedCount: number;
  errorDetails?: string | null;
  summaryJson?: string | null;
}

export interface DashboardSummaryDto {
  totalRawPunches: number;
  unsyncedPunchesCount: number;
  todayRawPunches: number;
  todayEmployeeAttendanceCount: number;
  activeDevicesCount: number;
  totalDevicesCount: number;
  todaySmsSentCount: number;
  pendingOutboxCount: number;
  failedOutboxCount: number;
  isDryRunMode: boolean;
  activePeriodName?: string | null;
  activeSessionName?: string | null;
  schedules: JobScheduleDto[];
  recentExecutions: JobExecutionDto[];
}

export interface DeviceRuntimeConfigDto {
  deviceId: number;
  deviceName: string;
  deviceIp: string;
  devicePort: string;
  deviceMachineNumber?: string | null;
  status: boolean;
  pingIntervalSeconds: number;
  reconnectRetryLimit: number;
  reconnectDelaySeconds: number;
  autoClearDeviceLogsAfterVerifiedSync: boolean;
  dailyWindowStart: string;
  dailyWindowEnd: string;
}

export interface RawPunchDto {
  attendaceId: number;
  enrollmentNumber: number;
  machineNumber: number;
  verifyMethod: number;
  punchDate: string;
  punchTime: string;
  syncStatus?: boolean | null;
}

export interface EmployeeAttendanceDto {
  empHeaderId: number;
  empId?: string | null;
  employeeName?: string | null;
  punchDate: string;
  startTime?: string | null;
  endTime?: string | null;
  inTime?: string | null;
  outTime?: string | null;
  timeLate?: number | null;
  earlyLeave?: number | null;
  deviceNumber?: number | null;
  mobile?: string | null;
  syncStatus?: string | null;
}

export interface CollectionLineDto {
  receiveTypeId: string;
  receiveTypeName: string;
  billAmount: number;
  discountAmount: number;
  netReceived: number;
  transactionCount: number;
}

export interface CollectionSummaryDto {
  reportType: string;
  periodLabel: string;
  totalBillAmount: number;
  totalDiscountAmount: number;
  totalNetReceived: number;
  totalBillCount: number;
  uniqueStudentCount: number;
  breakdown: CollectionLineDto[];
}

export interface DueStudentRowDto {
  studentId: string;
  studentName: string;
  mobile: string;
  billAmount: number;
  className: string;
  lastPaidMonth: string;
  dueMonthName: string;
  dueMonths: number;
  sectionName?: string | null;
  campusName?: string | null;
  totalDue: number;
}

export interface ClassWiseDueSummaryDto {
  className: string;
  studentCount: number;
  totalDueMonths: number;
  totalDueAmount: number;
}

export interface DueListReportDto {
  sessionId: number;
  sessionName: string;
  generatedAt: string;
  totalStudents: number;
  grandTotalDue: number;
  classSummaries: ClassWiseDueSummaryDto[];
  students: DueStudentRowDto[];
}

export interface DueSmsHistoryDto {
  dueSmsHistoryId: number;
  studentId: string;
  studentName?: string | null;
  mobileNumber?: string | null;
  billAmount: number;
  className?: string | null;
  lastPaidMonth: string;
  dueType: number;
  smsSendingDate: string;
  messageId?: string | null;
  responseMessage?: string | null;
  isError?: boolean | null;
  errorCode?: number | null;
}

export interface SystemSettingDto {
  key: string;
  category: string;
  value: string;
  dataType: string;
  description: string;
  isSensitive: boolean;
  updatedAt: string;
  updatedBy: string;
}

export interface ServiceSettingDto {
  serviceId: number;
  serviceName: string;
  serviceShortName: string;
  emailId: number;
  alternativeEmailId?: number | null;
  status: boolean;
  updatedDate?: string | null;
}

export interface EmailSettingDto {
  emailId: number;
  emailName: string;
  emailShortName: string;
  hasSmtpPassword: boolean;
  status: boolean;
  updateDate?: string | null;
}

export interface TemplateDto {
  flexValueId: number;
  flexValue: string;
  flexShortValue?: string | null;
  categoryCode?: string | null;
  templateText?: string | null;
}

export interface OutboxItemDto {
  outboxId: number;
  channel: string;
  recipient: string;
  subject?: string | null;
  body: string;
  status: string;
  retryCount: number;
  maxRetries: number;
  lastError?: string | null;
  createdAt: string;
  processedAt?: string | null;
}

export interface AuditTrailDto {
  auditId: number;
  actor: string;
  action: string;
  entityName: string;
  entityKey: string;
  oldValueJson?: string | null;
  newValueJson?: string | null;
  createdAt: string;
}

export interface SmsSendResultDto {
  success: boolean;
  isDryRun: boolean;
  messageId?: string | null;
  responseMessage?: string | null;
  errorCode?: number | null;
  gatewayUsed?: string | null;
}

export interface EmailSendResultDto {
  success: boolean;
  usedBackup: boolean;
  isDryRun: boolean;
  errorMessage?: string | null;
  senderEmailUsed?: string | null;
}

export interface SingleTestNotificationResult {
  smsResult?: SmsSendResultDto | null;
  emailResult?: EmailSendResultDto | null;
  smsTargetUsed?: string | null;
  emailTargetUsed?: string | null;
  errorMessage?: string | null;
  smsTextSent?: string | null;
  emailSubjectSent?: string | null;
  attachmentBytes?: number | null;
}
