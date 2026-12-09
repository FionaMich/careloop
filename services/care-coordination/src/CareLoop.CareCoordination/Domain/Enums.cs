namespace CareLoop.CareCoordination.Domain;

public enum CaseState { Open, InProgress, Closed }

// Numeric order is the sort order: the worklist sorts on the stored integer.
public enum Priority { Low, Medium, High, Urgent }

public enum ReasonKind { AlertRaised, MissedCheckIn, ReferralOverdue }

public enum CareTier { Low, Medium, High }
