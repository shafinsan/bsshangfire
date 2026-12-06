namespace BSS.Domain.Enums;

public enum SmsGatewayType
{
    UserBased = 1,
    SslWirelessApiToken = 2,
    RtCommunications = 3,
    AlphaNet = 4
}

public enum MaskingType
{
    Masking = 1,
    NonMasking = 2
}

public enum DueTier
{
    SingleMonth = 1,
    TwoMonths = 2,
    MoreThanTwoMonths = 3,
    All = 4
}

public enum NotificationChannel
{
    Sms = 1,
    Email = 2
}

public enum OutboxStatus
{
    Pending = 0,
    Processing = 1,
    Sent = 2,
    Failed = 3,
    DryRun = 4
}

public enum JobExecutionStatus
{
    Running = 1,
    Succeeded = 2,
    PartialSuccess = 3,
    Failed = 4,
    SkippedDisabled = 5,
    SkippedIdempotent = 6,
    SkippedInactivePeriod = 7
}
