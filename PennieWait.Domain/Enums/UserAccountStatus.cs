namespace PennieWait.Domain.Enums;

public enum UserAccountStatus
{
    Active = 1,
    Restricted = 2,
    Suspended = 3,
    Deactivated = 4,
    Closed = 5
}


public enum AccountRestrictionReason
{
    None = 0,
    TermsViolation = 1,
    SuspiciousActivity = 2,
    SuspectedFraud = 3,
    SecurityReview = 4,
    ComplianceHold = 5,
    UserRequestedDeactivation = 6,
    AdministrativeAction = 7
}

/// <summary>
/// Discrete actions a user can attempt. Used by the feature-gate helper
/// to decide, per user, what's currently allowed.
/// </summary>
public enum UserAction
{
    Login = 1,
    WalletCreation = 2,
    SensitiveOperation = 3,
    ReceivePayout = 4,
    BalanceTopUp = 5,
}

public enum OnboardingStage
{
    Register = 1,
    Verify = 2,
    Bank = 3,
    Pin = 4,
    Agreement = 5,
    Privacy = 6,
    Terms = 7,
    Completed = 8
}