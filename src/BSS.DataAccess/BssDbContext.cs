using BSS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BSS.DataAccess;

public class BssDbContext : DbContext
{
    public BssDbContext(DbContextOptions<BssDbContext> options) : base(options)
    {
    }

    // Existing ERP Tables & Views
    public DbSet<BssServiceSetting> ServiceSettings => Set<BssServiceSetting>();
    public DbSet<BssEmailSetting> EmailSettings => Set<BssEmailSetting>();
    public DbSet<BssSmsGatewaySetup> SmsGatewaySetups => Set<BssSmsGatewaySetup>();
    public DbSet<BssSmsHistory> SmsHistories => Set<BssSmsHistory>();
    public DbSet<BssDueSmsHistory> DueSmsHistories => Set<BssDueSmsHistory>();
    public DbSet<BssAttendanceDevice> AttendanceDevices => Set<BssAttendanceDevice>();
    public DbSet<BssAttendanceZk> AttendanceZk => Set<BssAttendanceZk>();
    public DbSet<BssAttendanceEmployee> AttendanceEmployees => Set<BssAttendanceEmployee>();
    public DbSet<BssStudent> Students => Set<BssStudent>();
    public DbSet<BssStudentView> StudentViews => Set<BssStudentView>();
    public DbSet<HrEmployee> Employees => Set<HrEmployee>();
    public DbSet<HrEmployeeView> EmployeeViews => Set<HrEmployeeView>();
    public DbSet<HrShift> Shifts => Set<HrShift>();
    public DbSet<HrEmployeeShift> EmployeeShifts => Set<HrEmployeeShift>();
    public DbSet<HrExcepShift> ExceptionShifts => Set<HrExcepShift>();
    public DbSet<FndPeriod> Periods => Set<FndPeriod>();
    public DbSet<FndFlexValueSet> FlexValueSets => Set<FndFlexValueSet>();
    public DbSet<FndFlexValue> FlexValues => Set<FndFlexValue>();
    public DbSet<BssRecipientGroup> RecipientGroups => Set<BssRecipientGroup>();
    public DbSet<BssAlert> Alerts => Set<BssAlert>();
    public DbSet<BssSession> Sessions => Set<BssSession>();
    public DbSet<BssCampus> Campuses => Set<BssCampus>();

    // New Automation Schema Tables (auto.*)
    public DbSet<AutomationSetting> AutomationSettings => Set<AutomationSetting>();
    public DbSet<JobScheduleConfig> JobScheduleConfigs => Set<JobScheduleConfig>();
    public DbSet<JobExecutionLog> JobExecutionLogs => Set<JobExecutionLog>();
    public DbSet<NotificationOutbox> NotificationOutboxes => Set<NotificationOutbox>();
    public DbSet<AuditTrail> AuditTrails => Set<AuditTrail>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BssServiceSetting>(e =>
        {
            e.ToTable("BSS_SERVICE_SETTINGS");
            e.HasKey(x => x.ServiceId);
            e.Property(x => x.ServiceId).HasColumnName("SERVICE_ID");
            e.Property(x => x.ServiceName).HasColumnName("SERVICE_NAME");
            e.Property(x => x.ServiceShortName).HasColumnName("SERVICE_SHORT_NAME").HasMaxLength(250);
            e.Property(x => x.Email).HasColumnName("EMAIL");
            e.Property(x => x.AlternativeEmail).HasColumnName("ALTERNATIVE_EMAIL");
            e.Property(x => x.Status).HasColumnName("STATUS");
            e.Property(x => x.Attribute1).HasColumnName("ATTRIBUTE1");
            e.Property(x => x.Attribute2).HasColumnName("ATTRIBUTE2");
            e.Property(x => x.UpdatedDate).HasColumnName("UPDATED_DATE").HasColumnType("date");
        });

        modelBuilder.Entity<BssEmailSetting>(e =>
        {
            e.ToTable("BSS_EMAIL_SETTINGS");
            e.HasKey(x => x.EmailId);
            e.Property(x => x.EmailId).HasColumnName("EMAIL_ID");
            e.Property(x => x.EmailName).HasColumnName("EMAIL_NAME").HasMaxLength(100);
            e.Property(x => x.EmailShortName).HasColumnName("EMAIL_SHORT_NAME").HasMaxLength(100);
            e.Property(x => x.Password).HasColumnName("PASSWORD").HasMaxLength(100);
            e.Property(x => x.SmtpAuthenticatePassword).HasColumnName("SMTP_AUTHENTICATE_PASSWORD").HasMaxLength(100);
            e.Property(x => x.Status).HasColumnName("STATUS");
            e.Property(x => x.Attribute1).HasColumnName("ATTRIBUTE1");
            e.Property(x => x.Attribute2).HasColumnName("ATTRIBUTE2");
            e.Property(x => x.UpdateDate).HasColumnName("UPDATE_DATE").HasColumnType("datetime");
        });

        modelBuilder.Entity<BssSmsGatewaySetup>(e =>
        {
            e.ToTable("BSS_SMS_GATEWAY_SETUP");
            e.HasKey(x => x.SmsSetupId);
            e.Property(x => x.SmsSetupId).HasColumnName("SMS_SETUP_ID");
            e.Property(x => x.GateWayType).HasColumnName("GateWayType");
            e.Property(x => x.Url).HasColumnName("URL").HasMaxLength(200);
            e.Property(x => x.UserId).HasColumnName("USER_ID").HasMaxLength(200);
            e.Property(x => x.Password).HasColumnName("PASSWORD").HasMaxLength(100);
            e.Property(x => x.ApiToken).HasColumnName("API_TOKEN").HasMaxLength(250);
            e.Property(x => x.Sid).HasColumnName("SID").HasMaxLength(50);
            e.Property(x => x.Status).HasColumnName("STATUS");
            e.Property(x => x.Attribute1).HasColumnName("ATTRIBUTE1").HasMaxLength(250);
            e.Property(x => x.MaskType).HasColumnName("MASK_TYPE");
        });

        modelBuilder.Entity<BssSmsHistory>(e =>
        {
            e.ToTable("BSS_SMS_HISTORY");
            e.HasKey(x => new { x.SmsId, x.SentTo });
            e.Property(x => x.SmsId).HasColumnName("SMS_ID").ValueGeneratedOnAdd();
            e.Property(x => x.SentTo).HasColumnName("SENT_TO").HasMaxLength(100);
            e.Property(x => x.SmsSubject).HasColumnName("SMS_SUBJECT").HasMaxLength(200);
            e.Property(x => x.SmsContent).HasColumnName("SMS_CONTENT").HasMaxLength(200);
            e.Property(x => x.IsSend).HasColumnName("IS_SEND");
            e.Property(x => x.SendCount).HasColumnName("SEND_COUNT");
            e.Property(x => x.Status).HasColumnName("STATUS");
            e.Property(x => x.StatusText).HasColumnName("STATUS_TEXT").HasMaxLength(200);
            e.Property(x => x.ErrorCode).HasColumnName("ERROR_CODE");
            e.Property(x => x.ErrorText).HasColumnName("ERROR_TEXT").HasMaxLength(200);
            e.Property(x => x.Attribute1).HasColumnName("ATTRIBUTE1").HasMaxLength(250);
            e.Property(x => x.Attribute2).HasColumnName("ATTRIBUTE2").HasMaxLength(250);
            e.Property(x => x.CreationDate).HasColumnName("CREATION_DATE").HasColumnType("datetime");
        });

        modelBuilder.Entity<BssDueSmsHistory>(e =>
        {
            e.ToTable("BSS_DUE_SMS_HISTORY");
            e.HasKey(x => x.DueSmsHistoryId);
            e.Property(x => x.DueSmsHistoryId).HasColumnName("DueSmsHistoryId");
            e.Property(x => x.StudentId).HasColumnName("StudentId").HasMaxLength(30);
            e.Property(x => x.StudentName).HasColumnName("StudentName").HasMaxLength(50);
            e.Property(x => x.MobileNumber).HasColumnName("MobileNumber").HasMaxLength(50);
            e.Property(x => x.BillAmount).HasColumnName("BillAmount").HasColumnType("money");
            e.Property(x => x.ClassName).HasColumnName("ClassName").HasMaxLength(50);
            e.Property(x => x.LastPaidMonth).HasColumnName("LastPaidMonth").HasMaxLength(50);
            e.Property(x => x.DueType).HasColumnName("DueType");
            e.Property(x => x.SmsSendingDate).HasColumnName("SmsSendingDate").HasColumnType("datetime");
            e.Property(x => x.MessageId).HasColumnName("MessageId");
            e.Property(x => x.ResponseMessage).HasColumnName("ResponseMessage");
            e.Property(x => x.IsError).HasColumnName("IsError");
            e.Property(x => x.ErrorCode).HasColumnName("ErrorCode");
            e.Property(x => x.SyncStatus).HasColumnName("SyncStatus").HasMaxLength(250);
            e.Property(x => x.CreatedBy).HasColumnName("CREATED_BY");
            e.Property(x => x.CreationDate).HasColumnName("CREATION_DATE").HasColumnType("datetime");
        });

        modelBuilder.Entity<BssAttendanceDevice>(e =>
        {
            e.ToTable("BSS_ATTENDANCE_DEVICES");
            e.HasKey(x => x.DeviceId);
            e.Property(x => x.DeviceId).HasColumnName("DeviceId");
            e.Property(x => x.DeviceName).HasColumnName("DeviceName").HasMaxLength(250);
            e.Property(x => x.DeviceIp).HasColumnName("DeviceIP").HasMaxLength(250);
            e.Property(x => x.DevicePort).HasColumnName("DevicePort").HasMaxLength(250);
            e.Property(x => x.DeviceLocation).HasColumnName("DeviceLocation");
            e.Property(x => x.DeviceFor).HasColumnName("DeviceFor");
            e.Property(x => x.DeviceSerial).HasColumnName("DeviceSerial").HasMaxLength(250);
            e.Property(x => x.DeviceMac).HasColumnName("DeviceMAC").HasMaxLength(250);
            e.Property(x => x.DeviceFirmwareVersion).HasColumnName("DeviceFirmwareVersion").HasMaxLength(50);
            e.Property(x => x.DeviceSdkversion).HasColumnName("DeviceSDKVersion").HasMaxLength(250);
            e.Property(x => x.DeviceProductCode).HasColumnName("DeviceProductCode").HasMaxLength(250);
            e.Property(x => x.DeviceMachineNumber).HasColumnName("DeviceMachineNumber").HasMaxLength(250);
            e.Property(x => x.DeviceLastSynced).HasColumnName("DeviceLastSynced").HasColumnType("date");
            e.Property(x => x.DeviceUserCount).HasColumnName("DeviceUserCount");
            e.Property(x => x.DeviceTrxCount).HasColumnName("DeviceTrxCount");
            e.Property(x => x.Status).HasColumnName("Status");
            e.Property(x => x.DeviceAddedDate).HasColumnName("DeviceAddedDate").HasColumnType("date");
            e.Property(x => x.DeviceUpdateDate).HasColumnName("DeviceUpdateDate").HasColumnType("date");
        });

        modelBuilder.Entity<BssAttendanceZk>(e =>
        {
            e.ToTable("BSS_ATTENDANCE_ZK");
            e.HasKey(x => x.AttendaceId);
            e.Property(x => x.AttendaceId).HasColumnName("AttendaceID");
            e.Property(x => x.EnrollmentNumber).HasColumnName("Enrollment_Number");
            e.Property(x => x.MachineNumber).HasColumnName("Machine_Number");
            e.Property(x => x.InOutMode).HasColumnName("InOut_Mode");
            e.Property(x => x.VerifyMethod).HasColumnName("Verify_Method");
            e.Property(x => x.PunchDate).HasColumnName("Punch_Date").HasColumnType("date");
            e.Property(x => x.PunchTime).HasColumnName("Punch_Time");
            e.Property(x => x.WorkCode).HasColumnName("Work_Code");
            e.Property(x => x.SyncStatus).HasColumnName("Sync_Status");
        });

        modelBuilder.Entity<BssAttendanceEmployee>(e =>
        {
            e.ToTable("BSS_ATTENDANCE_EMPLOYEE");
            e.HasKey(x => new { x.EmpHeaderId, x.PunchDate });
            e.Property(x => x.EmpHeaderId).HasColumnName("EMP_HEADER_ID");
            e.Property(x => x.PunchDate).HasColumnName("PUNCH_DATE").HasColumnType("datetime");
            e.Property(x => x.CardNumber).HasColumnName("CARD_NUMBER").HasMaxLength(50);
            e.Property(x => x.StartTime).HasColumnName("START_TIME").HasMaxLength(50);
            e.Property(x => x.EndTime).HasColumnName("END_TIME").HasMaxLength(50);
            e.Property(x => x.InTime).HasColumnName("IN_TIME").HasMaxLength(50);
            e.Property(x => x.OutTime).HasColumnName("OUT_TIME").HasMaxLength(50);
            e.Property(x => x.TimeLate).HasColumnName("TIME_LATE");
            e.Property(x => x.EarlyLeave).HasColumnName("EARLY_LEAVE");
            e.Property(x => x.DoorNumber).HasColumnName("DOOR_NUMBER");
            e.Property(x => x.IsInValid).HasColumnName("IS_IN_VALID");
            e.Property(x => x.AttState).HasColumnName("ATT_STATE");
            e.Property(x => x.VerifyMethod).HasColumnName("VERIFY_METHOD");
            e.Property(x => x.WorkCode).HasColumnName("WORK_CODE");
            e.Property(x => x.DeviceNumber).HasColumnName("DEVICE_NUMBER");
            e.Property(x => x.EmpId).HasColumnName("EMP_ID").HasMaxLength(30);
            e.Property(x => x.Mobile).HasColumnName("MOBILE").HasMaxLength(20);
            e.Property(x => x.Email).HasColumnName("EMAIL").HasMaxLength(100);
            e.Property(x => x.InSmsAlertStatus).HasColumnName("IN_SMS_ALERT_STATUS");
            e.Property(x => x.OutSmsAlertStatus).HasColumnName("OUT_SMS_ALERT_STATUS");
            e.Property(x => x.InEmailAlertStatus).HasColumnName("IN_EMAIL_ALERT_STATUS");
            e.Property(x => x.OutEmailAlertStatus).HasColumnName("OUT_EMAIL_ALERT_STATUS");
            e.Property(x => x.SyncStatus).HasColumnName("SYNC_STATUS").HasMaxLength(5);
        });

        modelBuilder.Entity<BssStudent>(e =>
        {
            e.ToTable("BSS_STUDENT");
            e.HasKey(x => x.StudentHeaderId);
            e.Property(x => x.StudentHeaderId).HasColumnName("STUDENT_HEADER_ID");
            e.Property(x => x.StudentId).HasColumnName("STUDENT_ID").HasMaxLength(15);
            e.Property(x => x.FirstName).HasColumnName("FIRST_NAME").HasMaxLength(30);
            e.Property(x => x.MiddleName).HasColumnName("MIDDLE_NAME").HasMaxLength(30);
            e.Property(x => x.LastName).HasColumnName("LAST_NAME").HasMaxLength(30);
            e.Property(x => x.CampusId).HasColumnName("CAMPUS_ID");
            e.Property(x => x.ClassId).HasColumnName("CLASS_ID");
            e.Property(x => x.SectionId).HasColumnName("SECTION_ID");
            e.Property(x => x.SessionId).HasColumnName("SESSION_ID");
            e.Property(x => x.Mobile).HasColumnName("MOBILE").HasMaxLength(20);
            e.Property(x => x.Email).HasColumnName("EMAIL").HasMaxLength(100);
            e.Property(x => x.ProximityNum).HasColumnName("PROXIMITY_NUM").HasMaxLength(30);
            e.Property(x => x.Status).HasColumnName("STATUS");
            e.Property(x => x.Attribute14).HasColumnName("ATTRIBUTE14").HasMaxLength(250);
        });

        modelBuilder.Entity<BssStudentView>(e =>
        {
            e.HasNoKey();
            e.ToView("BSS_STUDENT_VW");
            e.Property(x => x.StudentHeaderId).HasColumnName("STUDENT_HEADER_ID");
            e.Property(x => x.StudentId).HasColumnName("STUDENT_ID");
            e.Property(x => x.StudentName).HasColumnName("STUDENT_NAME");
            e.Property(x => x.ClassName).HasColumnName("CLASS_NAME");
            e.Property(x => x.SectionName).HasColumnName("SECTION_NAME");
            e.Property(x => x.CampusId).HasColumnName("CAMPUS_ID");
            e.Property(x => x.Campus).HasColumnName("CAMPUS");
            e.Property(x => x.Mobile).HasColumnName("MOBILE");
            e.Property(x => x.Email).HasColumnName("EMAIL");
            e.Property(x => x.Status).HasColumnName("STATUS");
        });

        modelBuilder.Entity<HrEmployee>(e =>
        {
            e.ToTable("HR_EMPLOYEE");
            e.HasKey(x => x.EmpHeaderId);
            e.Property(x => x.EmpHeaderId).HasColumnName("EMP_HEADER_ID");
            e.Property(x => x.EmpId).HasColumnName("EMP_ID").HasMaxLength(15);
            e.Property(x => x.EmpFirstName).HasColumnName("EMP_FIRST_NAME").HasMaxLength(30);
            e.Property(x => x.EmpMiddleName).HasColumnName("EMP_MIDDLE_NAME").HasMaxLength(30);
            e.Property(x => x.EmpLastName).HasColumnName("EMP_LAST_NAME").HasMaxLength(30);
            e.Property(x => x.DeptId).HasColumnName("DEPT_ID");
            e.Property(x => x.PunchCardId).HasColumnName("PUNCH_CARD_ID").HasMaxLength(20);
            e.Property(x => x.StartTime).HasColumnName("START_TIME").HasMaxLength(20);
            e.Property(x => x.EndTime).HasColumnName("END_TIME").HasMaxLength(20);
            e.Property(x => x.Mobile).HasColumnName("MOBILE").HasMaxLength(20);
            e.Property(x => x.Email).HasColumnName("EMAIL").HasMaxLength(100);
            e.Property(x => x.Status).HasColumnName("STATUS");
            e.Property(x => x.Attribute14).HasColumnName("ATTRIBUTE14").HasMaxLength(250);
        });

        modelBuilder.Entity<HrEmployeeView>(e =>
        {
            e.HasNoKey();
            e.ToView("HR_EMPLOYEE_VW");
            e.Property(x => x.EmpHeaderId).HasColumnName("EMP_HEADER_ID");
            e.Property(x => x.EmpId).HasColumnName("EMP_ID");
            e.Property(x => x.Name).HasColumnName("NAME");
            e.Property(x => x.Department).HasColumnName("Department");
            e.Property(x => x.Designation).HasColumnName("DESIGNATION");
            e.Property(x => x.Mobile).HasColumnName("MOBILE");
            e.Property(x => x.Email).HasColumnName("EMAIL");
            e.Property(x => x.StartTime).HasColumnName("START_TIME");
            e.Property(x => x.EndTime).HasColumnName("END_TIME");
            e.Property(x => x.Status).HasColumnName("STATUS");
        });

        modelBuilder.Entity<HrShift>(e =>
        {
            e.ToTable("HR_SHIFT");
            e.HasKey(x => x.ShiftId);
            e.Property(x => x.ShiftId).HasColumnName("SHIFT_ID");
            e.Property(x => x.ShiftName).HasColumnName("SHIFT_NAME").HasMaxLength(50);
            e.Property(x => x.DayOfWeek).HasColumnName("DAY_OF_WEEK").HasMaxLength(50);
            e.Property(x => x.ShiftStartTime).HasColumnName("SHIFT_START_TIME").HasMaxLength(50);
            e.Property(x => x.ShiftEndTime).HasColumnName("SHIFT_END_TIME").HasMaxLength(50);
            e.Property(x => x.Status).HasColumnName("STATUS");
        });

        modelBuilder.Entity<HrEmployeeShift>(e =>
        {
            e.ToTable("HR_EMPLOYEE_SHIFT");
            e.HasKey(x => new { x.EmpHeaderId, x.ShiftId });
            e.Property(x => x.EmpHeaderId).HasColumnName("EMP_HEADER_ID");
            e.Property(x => x.ShiftId).HasColumnName("SHIFT_ID");
            e.Property(x => x.StartDate).HasColumnName("START_DATE").HasColumnType("datetime");
            e.Property(x => x.EndDate).HasColumnName("END_DATE").HasColumnType("datetime");
            e.Property(x => x.Status).HasColumnName("STATUS");
        });

        modelBuilder.Entity<HrExcepShift>(e =>
        {
            e.ToTable("HR_EXCEP_SHIFT");
            e.HasKey(x => new { x.EmpHeaderId, x.ShiftDate });
            e.Property(x => x.EmpHeaderId).HasColumnName("EMP_HEADER_ID");
            e.Property(x => x.ShiftDate).HasColumnName("SHIFT_DATE").HasColumnType("datetime");
            e.Property(x => x.ExcepType).HasColumnName("EXCEP_TYPE");
            e.Property(x => x.ShiftStartTime).HasColumnName("SHIFT_START_TIME").HasMaxLength(50);
            e.Property(x => x.ShiftEndTime).HasColumnName("SHIFT_END_TIME").HasMaxLength(50);
            e.Property(x => x.EffectiveFrom).HasColumnName("EFFECTIVE_FROM").HasColumnType("datetime");
            e.Property(x => x.EffectiveTo).HasColumnName("EFFECTIVE_TO").HasColumnType("datetime");
            e.Property(x => x.Status).HasColumnName("STATUS");
        });

        modelBuilder.Entity<FndPeriod>(e =>
        {
            e.ToTable("FND_PERIODS");
            e.HasKey(x => x.PeriodId);
            e.Property(x => x.PeriodId).HasColumnName("PERIOD_ID");
            e.Property(x => x.PeriodName).HasColumnName("PERIOD_NAME").HasMaxLength(256);
            e.Property(x => x.Status).HasColumnName("STATUS");
            e.Property(x => x.SessionId).HasColumnName("SESSION_ID");
            e.Property(x => x.Attribute1).HasColumnName("ATTRIBUTE1").HasMaxLength(250);
            e.Property(x => x.StartDate).HasColumnName("START_DATE").HasColumnType("datetime");
            e.Property(x => x.EndDate).HasColumnName("END_DATE").HasColumnType("datetime");
        });

        modelBuilder.Entity<FndFlexValueSet>(e =>
        {
            e.ToTable("FND_FLEX_VALUE_SETS");
            e.HasKey(x => x.FlexValueSetId);
            e.Property(x => x.FlexValueSetId).HasColumnName("FLEX_VALUE_SET_ID");
            e.Property(x => x.FlexValueSetName).HasColumnName("FLEX_VALUE_SET_NAME").HasMaxLength(100);
            e.Property(x => x.FlexValueShortName).HasColumnName("FLEX_VALUE_SHORT_NAME");
        });

        modelBuilder.Entity<FndFlexValue>(e =>
        {
            e.ToTable("FND_FLEX_VALUE");
            e.HasKey(x => x.FlexValueId);
            e.Property(x => x.FlexValueId).HasColumnName("FLEX_VALUE_ID");
            e.Property(x => x.FlexValue).HasColumnName("FLEX_VALUE").HasMaxLength(100);
            e.Property(x => x.FlexShortValue).HasColumnName("FLEX_SHORT_VALUE").HasMaxLength(50);
            e.Property(x => x.FlexValueSetId).HasColumnName("FLEX_VALUE_SET_ID");
            e.Property(x => x.Attribute1).HasColumnName("ATTRIBUTE1").HasMaxLength(250);
            e.Property(x => x.Attribute2).HasColumnName("ATTRIBUTE2").HasMaxLength(250);
        });

        modelBuilder.Entity<BssRecipientGroup>(e =>
        {
            e.ToTable("BSS_RECIPIENT_GROUP");
            e.HasKey(x => x.GroupId);
            e.Property(x => x.GroupId).HasColumnName("GroupId");
            e.Property(x => x.GroupName).HasColumnName("GroupName");
            e.Property(x => x.Status).HasColumnName("Status");
            e.Property(x => x.Attribute1).HasColumnName("ATTRIBUTE1").HasMaxLength(250);
            e.Property(x => x.Attribute4).HasColumnName("ATTRIBUTE4").HasMaxLength(250);
            e.Property(x => x.AllowEmail).HasColumnName("AllowEmail");
            e.Property(x => x.AllowSms).HasColumnName("AllowSMS");
        });

        modelBuilder.Entity<BssAlert>(e =>
        {
            e.ToTable("BSS_ALERT");
            e.HasKey(x => x.AlertId);
            e.Property(x => x.AlertId).HasColumnName("ALERT_ID");
            e.Property(x => x.AlertName).HasColumnName("ALERT_NAME").HasMaxLength(200);
            e.Property(x => x.AlertGroup).HasColumnName("ALERT_GROUP");
            e.Property(x => x.AlertTypeId).HasColumnName("ALERT_TYPE_ID");
            e.Property(x => x.AlertMessage).HasColumnName("ALERT_MESSAGE");
            e.Property(x => x.AlertDate).HasColumnName("ALERT_DATE").HasMaxLength(50);
            e.Property(x => x.Status).HasColumnName("STATUS");
            e.Property(x => x.Attribute1).HasColumnName("ATTRIBUTE1").HasMaxLength(250);
        });

        modelBuilder.Entity<BssSession>(e =>
        {
            e.ToTable("BSS_SESSION");
            e.HasKey(x => x.SessionId);
            e.Property(x => x.SessionId).HasColumnName("SESSION_ID");
            e.Property(x => x.SessionName).HasColumnName("SESSION_NAME").HasMaxLength(50);
            e.Property(x => x.Status).HasColumnName("STATUS");
        });

        modelBuilder.Entity<BssCampus>(e =>
        {
            e.ToTable("BSS_CAMPUS");
            e.HasKey(x => x.CampusId);
            e.Property(x => x.CampusId).HasColumnName("CAMPUS_ID");
            e.Property(x => x.CampusName).HasColumnName("CAMPUS_NAME");
            e.Property(x => x.CampusTitle).HasColumnName("CAMPUS_TITLE");
        });

        // Dedicated auto.* Schema Tables
        modelBuilder.Entity<AutomationSetting>(e =>
        {
            e.ToTable("SystemSettings", "auto");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(120);
            e.Property(x => x.Category).HasMaxLength(60);
            e.Property(x => x.DataType).HasMaxLength(30);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.UpdatedBy).HasMaxLength(100);
        });

        modelBuilder.Entity<JobScheduleConfig>(e =>
        {
            e.ToTable("JobScheduleConfigs", "auto");
            e.HasKey(x => x.JobKey);
            e.Property(x => x.JobKey).HasMaxLength(80);
            e.Property(x => x.DisplayName).HasMaxLength(150);
            e.Property(x => x.ServiceShortName).HasMaxLength(100);
            e.Property(x => x.CronExpression).HasMaxLength(60);
            e.Property(x => x.TriggerDaysCsv).HasMaxLength(60);
            e.Property(x => x.TimeZoneId).HasMaxLength(80);
            e.Property(x => x.LastStatus).HasMaxLength(50);
        });

        modelBuilder.Entity<JobExecutionLog>(e =>
        {
            e.ToTable("JobExecutionLogs", "auto");
            e.HasKey(x => x.ExecutionId);
            e.Property(x => x.ExecutionId).UseIdentityColumn();
            e.Property(x => x.JobKey).HasMaxLength(80);
            e.Property(x => x.IdempotencyKey).HasMaxLength(150);
            e.Property(x => x.TriggerSource).HasMaxLength(40);
            e.HasIndex(x => new { x.IdempotencyKey, x.Status });
            e.HasIndex(x => new { x.JobKey, x.StartedAt });
        });

        modelBuilder.Entity<NotificationOutbox>(e =>
        {
            e.ToTable("NotificationOutbox", "auto");
            e.HasKey(x => x.OutboxId);
            e.Property(x => x.OutboxId).UseIdentityColumn();
            e.Property(x => x.Recipient).HasMaxLength(300);
            e.Property(x => x.Subject).HasMaxLength(300);
            e.Property(x => x.IdempotencyKey).HasMaxLength(200);
            e.HasIndex(x => new { x.Status, x.NextRetryAt });
            e.HasIndex(x => x.IdempotencyKey);
        });

        modelBuilder.Entity<AuditTrail>(e =>
        {
            e.ToTable("AuditTrails", "auto");
            e.HasKey(x => x.AuditId);
            e.Property(x => x.AuditId).UseIdentityColumn();
            e.Property(x => x.Actor).HasMaxLength(100);
            e.Property(x => x.Action).HasMaxLength(60);
            e.Property(x => x.EntityName).HasMaxLength(100);
            e.Property(x => x.EntityKey).HasMaxLength(120);
            e.HasIndex(x => x.CreatedAt);
        });
    }
}
