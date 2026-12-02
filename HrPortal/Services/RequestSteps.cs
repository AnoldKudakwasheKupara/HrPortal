using HrPortal.Entities;

namespace HrPortal.Services
{
    public enum StepState
    {
        Waiting,
        Current,
        Done,
        Failed
    }

    public sealed record RequestStep(string Label, StepState State);

    /// <summary>
    /// The stages a request passes through, for the tracker at the top
    /// of a request page: what is done, where it is now, and what is
    /// still to come. A supervisor step appears only for somebody who
    /// has a supervisor or whose request has been to one.
    /// </summary>
    public static class RequestSteps
    {
        public static List<RequestStep> ForLeave(LeaveRequest request, bool hasSupervisor, bool endsWithHr)
        {
            var actions = request.History.Select(h => h.Action).ToHashSet();
            var s = request.Status;

            var supervisor = hasSupervisor ||
                             s is LeaveRequestStatus.SupervisorReview or LeaveRequestStatus.SupervisorRejected ||
                             actions.Overlaps(new[] { LeaveRequestAction.ApprovedBySupervisor, LeaveRequestAction.RejectedBySupervisor, LeaveRequestAction.ReturnedBySupervisor });

            var director = actions.Overlaps(new[] { LeaveRequestAction.ApprovedByMD, LeaveRequestAction.RejectedByMD }) ||
                           s is LeaveRequestStatus.HRApproved or LeaveRequestStatus.MDReview ||
                           (!endsWithHr && s != LeaveRequestStatus.Approved);

            var steps = new List<(string Label, int Order)> { ("Sent", 0) };

            if (supervisor)
                steps.Add(("Supervisor", 1));

            steps.Add(("HR", 2));

            if (director)
                steps.Add((Capital(Brand.Current.TheDirectorShort), 3));

            steps.Add(("Approved", 4));

            var at = s switch
            {
                LeaveRequestStatus.Draft or LeaveRequestStatus.ReturnedToEmployee => 0,
                LeaveRequestStatus.SupervisorReview or LeaveRequestStatus.SupervisorRejected => 1,
                LeaveRequestStatus.Submitted or LeaveRequestStatus.HRReview or LeaveRequestStatus.HRRejected => 2,
                LeaveRequestStatus.HRApproved or LeaveRequestStatus.MDReview or LeaveRequestStatus.Rejected => 3,
                _ => 4
            };

            var failed = s is LeaveRequestStatus.SupervisorRejected or LeaveRequestStatus.HRRejected or LeaveRequestStatus.Rejected;

            return Build(steps, at, failed, s == LeaveRequestStatus.Approved, s == LeaveRequestStatus.Cancelled);
        }

        public static List<RequestStep> ForLoan(LoanApplication application, bool hasSupervisor)
        {
            var s = application.Status;
            var actions = application.History.Select(h => h.Action).ToHashSet();

            var supervisor = hasSupervisor ||
                             s is LoanApplicationStatus.SupervisorReview or LoanApplicationStatus.SupervisorRejected ||
                             actions.Overlaps(new[] { LoanApplicationAction.ApprovedBySupervisor, LoanApplicationAction.RejectedBySupervisor, LoanApplicationAction.ReturnedBySupervisor });

            var steps = new List<(string Label, int Order)> { ("Sent", 0) };

            if (supervisor)
                steps.Add(("Supervisor", 1));

            steps.Add((Capital(Brand.Current.TheDirectorShort), 3));
            steps.Add(("Sanctioned", 4));

            var at = s switch
            {
                LoanApplicationStatus.Draft or LoanApplicationStatus.ReturnedToApplicant => 0,
                LoanApplicationStatus.SupervisorReview or LoanApplicationStatus.SupervisorRejected => 1,
                LoanApplicationStatus.Submitted or LoanApplicationStatus.Rejected => 3,
                _ => 4
            };

            var failed = s is LoanApplicationStatus.SupervisorRejected or LoanApplicationStatus.Rejected;

            return Build(steps, at, failed, s == LoanApplicationStatus.Approved, s == LoanApplicationStatus.Cancelled);
        }

        public static List<RequestStep> ForCourse(CourseApplication application, bool hasSupervisor)
        {
            var s = application.Status;
            var actions = application.History.Select(h => h.Action).ToHashSet();

            var supervisor = hasSupervisor ||
                             s is CourseApplicationStatus.SupervisorReview or CourseApplicationStatus.SupervisorRejected ||
                             actions.Overlaps(new[] { CourseApplicationAction.ApprovedBySupervisor, CourseApplicationAction.RejectedBySupervisor, CourseApplicationAction.ReturnedBySupervisor });

            var steps = new List<(string Label, int Order)> { ("Sent", 0) };

            if (supervisor)
                steps.Add(("Supervisor", 1));

            steps.Add(("HR", 2));
            steps.Add((Capital(Brand.Current.TheCourseApprover), 3));
            steps.Add(("Approved", 4));

            var at = s switch
            {
                CourseApplicationStatus.Draft or CourseApplicationStatus.ReturnedToApplicant => 0,
                CourseApplicationStatus.SupervisorReview or CourseApplicationStatus.SupervisorRejected => 1,
                CourseApplicationStatus.Submitted or CourseApplicationStatus.HrRejected => 2,
                CourseApplicationStatus.HrApproved or CourseApplicationStatus.Rejected => 3,
                _ => 4
            };

            var failed = s is CourseApplicationStatus.SupervisorRejected or CourseApplicationStatus.HrRejected or CourseApplicationStatus.Rejected;

            return Build(steps, at, failed, s == CourseApplicationStatus.Approved, s == CourseApplicationStatus.Cancelled);
        }

        /// <summary>
        /// Marks each step against where the request is. A request not
        /// yet sent, or sent back, is at the first step; a decision
        /// against it marks the step where it was made.
        /// </summary>
        private static List<RequestStep> Build(
            List<(string Label, int Order)> steps, int at, bool failed, bool finished, bool cancelled)
        {
            return steps.Select(step =>
            {
                var state =
                    cancelled ? (step.Order == 0 ? StepState.Done : StepState.Waiting)
                    : finished ? StepState.Done
                    : step.Order < at ? StepState.Done
                    : step.Order == at ? (failed ? StepState.Failed : StepState.Current)
                    : StepState.Waiting;

                if (!finished && !cancelled && at == 0 && step.Order == 0)
                    state = StepState.Current;

                return new RequestStep(
                    failed && step.Order == at ? "Declined" : cancelled && step.Order == 4 ? "Cancelled" : step.Label,
                    cancelled && step.Order == 4 ? StepState.Failed : state);
            }).ToList();
        }

        private static string Capital(string text)
        {
            var bare = text.StartsWith("the ", StringComparison.OrdinalIgnoreCase) ? text[4..]
                : text.StartsWith("a ", StringComparison.OrdinalIgnoreCase) ? text[2..]
                : text;

            return bare.Length == 0 ? bare : char.ToUpperInvariant(bare[0]) + bare[1..];
        }
    }
}
