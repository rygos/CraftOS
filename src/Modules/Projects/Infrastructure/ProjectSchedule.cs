using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Projects;

public sealed partial class OrderRegister
{
    private static ProjectSchedule ScheduleView(WorkState state, HashSet<Guid> packages, bool filtered)
    {
        var items = WorkCalendar.Arrange(state.Tasks.Values.ToArray(), state.Delays, state.Deadlines.Values)
            .Where(item => packages.Contains(item.Task.PackageId)).ToArray();
        var visible = items.Select(item => item.Task.Id).ToHashSet();
        var phases = items.Select(item => item.Task.PhaseId).ToHashSet();
        return new(state.Phases.Values.Where(p => !filtered || phases.Contains(p.Id)).ToArray(),
            items.Select(item => item with
            {
                Task = item.Task with { Predecessors = item.Task.Predecessors.Where(visible.Contains).ToArray() }
            }).ToArray(),
            state.Delays.Where(d => visible.Contains(d.TaskId)).ToArray(),
            state.Deadlines.Values.Where(d => visible.Contains(d.MilestoneId)).ToArray());
    }

    private static WorkEvent ScheduleChange(WorkState state, ProjectChange input, ProjectMember[] staff, Guid actor,
        DateTime now)
    {
        if (input.Phase is { } phase)
        {
            if (phase.Id.HasValue && !state.Phases.ContainsKey(phase.Id.Value)) throw Unknown();
            return new(Phase: new(phase.Id ?? Guid.CreateVersion7(), Label(phase.Title, 120)));
        }
        if (input.Task is { } task) return PlanTask(state, task, staff);
        if (input.Delay is { } delay)
        {
            if (!state.Tasks.TryGetValue(delay.TaskId, out var item)) throw Unknown();
            if (item.Done) throw Stale();
            if (delay.On == default || delay.Days < 1) throw BadPlan();
            var tasks = state.Tasks.Values.ToArray();
            var previous = WorkCalendar.Arrange(tasks, state.Delays, state.Deadlines.Values)
                .Single(t => t.Task.Id == item.Id);
            var shift = new WorkDelay(item.Id, delay.On, delay.Days, Label(delay.Cause, 500), previous.End,
                previous.End, actor, now);
            var updated = WorkCalendar.Arrange(tasks, state.Delays.Append(shift), state.Deadlines.Values)
                .Single(t => t.Task.Id == item.Id);
            return new(Delay: shift with { After = updated.End });
        }
        if (input.Deadline is { } request)
        {
            if (!state.Tasks.TryGetValue(request.MilestoneId, out var item)) throw Unknown();
            if (item.Kind != "milestone" || request.Date == default) throw BadPlan();
            var history = state.Deadlines.Values.Where(d => d.MilestoneId == item.Id).ToArray();
            var current = history.LastOrDefault(d => d.Status == "approved");
            if (item.Done || current?.Date == request.Date || history.Any(d => d.Status == "pending")) throw Stale();
            return new(Deadline: new(Guid.CreateVersion7(), item.Id, request.Date, Label(request.Reference, 160),
                Label(request.Reason, 500), actor, now, current == null ? "approved" : "pending", null, null, null));
        }
        if (input.ReviewDeadline is not { } review) throw BadPlan();
        if (!state.Deadlines.TryGetValue(review.RequestId, out var change)) throw Unknown();
        if (change.Status != "pending") throw Stale();
        if (actor == change.ActorId) throw Denied();
        return new(Deadline: change with
        {
            Status = review.Approved ? "approved" : "rejected", ReviewerId = actor, ReviewedAt = now,
            Note = Label(review.Note, 500)
        });
    }

    private static WorkEvent PlanTask(WorkState state, TaskInput input, ProjectMember[] staff)
    {
        if (!state.Phases.ContainsKey(input.PhaseId) || !state.Packages.TryGetValue(input.PackageId, out var package))
            throw Unknown();
        if (package.Done) throw Stale();
        var person = staff.SingleOrDefault(m => m.Person.UserId == input.ResponsibleId) ?? throw Unknown();
        var id = input.Id ?? Guid.CreateVersion7();
        if (input.Id != null)
        {
            if (!state.Tasks.TryGetValue(id, out var old)) throw Unknown();
            if (old.PackageId != input.PackageId || old.Kind != input.Kind || old.Done && input.Done) throw Stale();
        }
        var steps = input.Steps ?? [];
        if (input.Kind is not ("task" or "checklist" or "milestone") ||
            input.Kind == "milestone" && (steps.Length != 0 || input.Days != 1) ||
            input.Kind == "checklist" && steps.Length == 0 || steps.Any(step => step == null)) throw BadPlan();
        if (input.Done && (steps.Any(step => !step.Done) ||
            state.Deadlines.Values.Any(d => d.MilestoneId == id && d.Status == "pending"))) throw Stale();
        var task = new WorkTask(id, input.PhaseId, package.Id, input.Kind, Label(input.Title, 160), person.Person,
            input.Earliest, input.Days, input.Predecessors ?? [],
            steps.Select(step => step with { Title = Label(step.Title, 160) }).ToArray(), input.Done);
        var proposed = state.Tasks.Values.Where(t => t.Id != id).Append(task).ToArray();
        _ = WorkCalendar.Arrange(proposed, state.Delays, state.Deadlines.Values);
        return new(Task: task);
    }
}
