using HrPortal.Entities;
using HrPortal.Services;

namespace HrPortal.Tests.Common
{
    public class RequestStepsTests
    {
        private static string Show(List<RequestStep> steps) =>
            string.Join(" ", steps.Select(s => $"{s.Label}:{s.State}"));

        private static LeaveRequest Leave(LeaveRequestStatus status, params LeaveRequestAction[] done) => new()
        {
            Status = status,
            History = done.Select(a => new LeaveRequestHistory { Action = a }).ToList()
        };

        [Fact]
        public void Leave_with_the_supervisor_shows_where_it_is_and_what_comes_next()
        {
            var steps = RequestSteps.ForLeave(Leave(LeaveRequestStatus.SupervisorReview, LeaveRequestAction.Submitted), true, false);

            Assert.Equal("Sent:Done Supervisor:Current HR:Waiting MD:Waiting Approved:Waiting", Show(steps));
        }

        [Fact]
        public void Where_HR_decides_there_is_no_director_step()
        {
            var steps = RequestSteps.ForLeave(Leave(LeaveRequestStatus.Submitted), false, true);

            Assert.Equal("Sent:Done HR:Current Approved:Waiting", Show(steps));
        }

        [Fact]
        public void An_approved_request_is_done_all_the_way()
        {
            var steps = RequestSteps.ForLeave(
                Leave(LeaveRequestStatus.Approved, LeaveRequestAction.ApprovedByHR, LeaveRequestAction.ApprovedByMD), false, false);

            Assert.All(steps, s => Assert.Equal(StepState.Done, s.State));
            Assert.Contains(steps, s => s.Label == "MD");
        }

        [Fact]
        public void A_rejection_stops_at_the_step_that_made_it()
        {
            var steps = RequestSteps.ForLeave(Leave(LeaveRequestStatus.HRRejected), true, false);

            Assert.Equal("Sent:Done Supervisor:Done Declined:Failed MD:Waiting Approved:Waiting", Show(steps));
        }

        [Fact]
        public void A_draft_or_returned_request_is_still_with_the_employee()
        {
            Assert.Equal(StepState.Current, RequestSteps.ForLeave(Leave(LeaveRequestStatus.Draft), true, false)[0].State);
            Assert.Equal(StepState.Current, RequestSteps.ForLeave(Leave(LeaveRequestStatus.ReturnedToEmployee), true, false)[0].State);
        }

        [Fact]
        public void A_cancelled_request_says_so_at_the_end()
        {
            var steps = RequestSteps.ForLeave(Leave(LeaveRequestStatus.Cancelled), false, true);

            Assert.Equal("Cancelled:Failed", $"{steps[^1].Label}:{steps[^1].State}");
        }

        [Fact]
        public void A_loan_goes_from_the_supervisor_to_the_director()
        {
            var loan = new LoanApplication { Status = LoanApplicationStatus.Submitted };

            Assert.Equal("Sent:Done Supervisor:Done MD:Current Sanctioned:Waiting", Show(RequestSteps.ForLoan(loan, true)));
        }

        [Fact]
        public void A_course_cleared_by_HR_waits_on_its_approver()
        {
            var course = new CourseApplication { Status = CourseApplicationStatus.HrApproved };

            Assert.Equal(
                $"Sent:Done HR:Done {Brand.Current.TheCourseApprover.Replace("the ", "")[0].ToString().ToUpper()}{Brand.Current.TheCourseApprover.Replace("the ", "")[1..]}:Current Approved:Waiting",
                Show(RequestSteps.ForCourse(course, false)));
        }
    }
}
