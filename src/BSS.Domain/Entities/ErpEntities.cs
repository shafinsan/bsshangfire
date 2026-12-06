namespace BSS.Domain.Entities;

public class BssServiceSetting
{
    public int ServiceId { get; set; }
    public string ServiceName { get; set; } = string.Empty;
    public string ServiceShortName { get; set; } = string.Empty;
    public int Email { get; set; }
    public int? AlternativeEmail { get; set; }
    public bool Status { get; set; }
    public string? Attribute1 { get; set; }
    public string? Attribute2 { get; set; }
    public DateTime? UpdatedDate { get; set; }
}

public class BssEmailSetting
{
    public int EmailId { get; set; }
    public string EmailName { get; set; } = string.Empty;
    public string EmailShortName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string SmtpAuthenticatePassword { get; set; } = string.Empty;
    public bool Status { get; set; }
    public string? Attribute1 { get; set; }
    public string? Attribute2 { get; set; }
    public DateTime? UpdateDate { get; set; }
}

public class BssSmsGatewaySetup
{
    public int SmsSetupId { get; set; }
    public int GateWayType { get; set; }
    public string Url { get; set; } = string.Empty;
    public string? UserId { get; set; }
    public string? Password { get; set; }
    public string? ApiToken { get; set; }
    public string? Sid { get; set; }
    public bool Status { get; set; }
    public string? Attribute1 { get; set; }
    public int? MaskType { get; set; }
}

public class BssSmsHistory
{
    public long SmsId { get; set; }
    public string SentTo { get; set; } = string.Empty;
    public string? SmsSubject { get; set; }
    public string? SmsContent { get; set; }
    public bool? IsSend { get; set; }
    public int? SendCount { get; set; }
    public int? Status { get; set; }
    public string? StatusText { get; set; }
    public int? ErrorCode { get; set; }
    public string? ErrorText { get; set; }
    public string? Attribute1 { get; set; }
    public string? Attribute2 { get; set; }
    public DateTime? CreationDate { get; set; }
}

public class BssDueSmsHistory
{
    public int DueSmsHistoryId { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public string? StudentName { get; set; }
    public string? MobileNumber { get; set; }
    public decimal BillAmount { get; set; }
    public string? ClassName { get; set; }
    public string LastPaidMonth { get; set; } = string.Empty;
    public int DueType { get; set; }
    public DateTime SmsSendingDate { get; set; }
    public string? MessageId { get; set; }
    public string? ResponseMessage { get; set; }
    public bool? IsError { get; set; }
    public int? ErrorCode { get; set; }
    public string SyncStatus { get; set; } = "N";
    public long? CreatedBy { get; set; }
    public DateTime? CreationDate { get; set; }
}

public class BssAttendanceDevice
{
    public int DeviceId { get; set; }
    public string DeviceName { get; set; } = string.Empty;
    public string DeviceIp { get; set; } = string.Empty;
    public string DevicePort { get; set; } = string.Empty;
    public int? DeviceLocation { get; set; }
    public int? DeviceFor { get; set; }
    public string DeviceSerial { get; set; } = string.Empty;
    public string? DeviceMac { get; set; }
    public string? DeviceFirmwareVersion { get; set; }
    public string? DeviceSdkversion { get; set; }
    public string? DeviceProductCode { get; set; }
    public string? DeviceMachineNumber { get; set; }
    public DateTime? DeviceLastSynced { get; set; }
    public int? DeviceUserCount { get; set; }
    public int? DeviceTrxCount { get; set; }
    public bool Status { get; set; }
    public DateTime DeviceAddedDate { get; set; }
    public DateTime? DeviceUpdateDate { get; set; }
}

public class BssAttendanceZk
{
    public int AttendaceId { get; set; }
    public int EnrollmentNumber { get; set; }
    public int MachineNumber { get; set; }
    public int? InOutMode { get; set; }
    public int VerifyMethod { get; set; }
    public DateTime PunchDate { get; set; }
    public TimeSpan PunchTime { get; set; }
    public int? WorkCode { get; set; }
    public bool? SyncStatus { get; set; }
}

public class BssAttendanceEmployee
{
    public int EmpHeaderId { get; set; }
    public DateTime PunchDate { get; set; }
    public string? CardNumber { get; set; }
    public string? StartTime { get; set; }
    public string? EndTime { get; set; }
    public string? InTime { get; set; }
    public string? OutTime { get; set; }
    public int? TimeLate { get; set; }
    public int? EarlyLeave { get; set; }
    public int? DoorNumber { get; set; }
    public int? IsInValid { get; set; }
    public int? AttState { get; set; }
    public int? VerifyMethod { get; set; }
    public int? WorkCode { get; set; }
    public int? DeviceNumber { get; set; }
    public string? EmpId { get; set; }
    public string? Mobile { get; set; }
    public string? Email { get; set; }
    public bool? InSmsAlertStatus { get; set; }
    public bool? OutSmsAlertStatus { get; set; }
    public bool? InEmailAlertStatus { get; set; }
    public bool? OutEmailAlertStatus { get; set; }
    public string? SyncStatus { get; set; }
}

public class BssStudent
{
    public int StudentHeaderId { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string? MiddleName { get; set; }
    public string? LastName { get; set; }
    public int? CampusId { get; set; }
    public int? ClassId { get; set; }
    public int? SectionId { get; set; }
    public int? SessionId { get; set; }
    public string? Mobile { get; set; }
    public string? Email { get; set; }
    public string? ProximityNum { get; set; }
    public bool? Status { get; set; }
    public string? Attribute14 { get; set; }
}

public class BssStudentView
{
    public int StudentHeaderId { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public string? StudentName { get; set; }
    public string? ClassName { get; set; }
    public string? SectionName { get; set; }
    public int? CampusId { get; set; }
    public string Campus { get; set; } = string.Empty;
    public string? Mobile { get; set; }
    public string? Email { get; set; }
    public bool? Status { get; set; }
}

public class HrEmployee
{
    public int EmpHeaderId { get; set; }
    public string EmpId { get; set; } = string.Empty;
    public string EmpFirstName { get; set; } = string.Empty;
    public string? EmpMiddleName { get; set; }
    public string? EmpLastName { get; set; }
    public int? DeptId { get; set; }
    public string? PunchCardId { get; set; }
    public string StartTime { get; set; } = string.Empty;
    public string EndTime { get; set; } = string.Empty;
    public string? Mobile { get; set; }
    public string? Email { get; set; }
    public bool? Status { get; set; }
    public string? Attribute14 { get; set; }
}

public class HrEmployeeView
{
    public int EmpHeaderId { get; set; }
    public string EmpId { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string? Department { get; set; }
    public string? Designation { get; set; }
    public string? Mobile { get; set; }
    public string? Email { get; set; }
    public string StartTime { get; set; } = string.Empty;
    public string EndTime { get; set; } = string.Empty;
    public bool? Status { get; set; }
}

public class HrShift
{
    public int ShiftId { get; set; }
    public string? ShiftName { get; set; }
    public string? DayOfWeek { get; set; }
    public string? ShiftStartTime { get; set; }
    public string? ShiftEndTime { get; set; }
    public bool Status { get; set; }
}

public class HrEmployeeShift
{
    public int EmpHeaderId { get; set; }
    public int ShiftId { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public bool? Status { get; set; }
}

public class HrExcepShift
{
    public int EmpHeaderId { get; set; }
    public DateTime ShiftDate { get; set; }
    public int ExcepType { get; set; }
    public string? ShiftStartTime { get; set; }
    public string? ShiftEndTime { get; set; }
    public DateTime? EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }
    public bool Status { get; set; }
}

public class FndPeriod
{
    public int PeriodId { get; set; }
    public string PeriodName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int? SessionId { get; set; }
    public string? Attribute1 { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
}

public class FndFlexValueSet
{
    public int FlexValueSetId { get; set; }
    public string FlexValueSetName { get; set; } = string.Empty;
    public string? FlexValueShortName { get; set; }
}

public class FndFlexValue
{
    public int FlexValueId { get; set; }
    public string FlexValue { get; set; } = string.Empty;
    public string? FlexShortValue { get; set; }
    public int FlexValueSetId { get; set; }
    public string? Attribute1 { get; set; }
    public string? Attribute2 { get; set; }
}

public class BssRecipientGroup
{
    public int GroupId { get; set; }
    public string? GroupName { get; set; }
    public bool Status { get; set; }
    public string? Attribute1 { get; set; }
    public string? Attribute4 { get; set; }
    public bool? AllowEmail { get; set; }
    public bool? AllowSms { get; set; }
}

public class BssAlert
{
    public int AlertId { get; set; }
    public string? AlertName { get; set; }
    public int? AlertGroup { get; set; }
    public int? AlertTypeId { get; set; }
    public string? AlertMessage { get; set; }
    public string? AlertDate { get; set; }
    public bool? Status { get; set; }
    public string? Attribute1 { get; set; }
}

public class BssSession
{
    public int SessionId { get; set; }
    public string SessionName { get; set; } = string.Empty;
    public bool? Status { get; set; }
}

public class BssCampus
{
    public int CampusId { get; set; }
    public string CampusName { get; set; } = string.Empty;
    public string CampusTitle { get; set; } = string.Empty;
}
