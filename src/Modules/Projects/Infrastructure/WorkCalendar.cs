using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Projects;

public static class WorkCalendar
{
    // One forward pass through the dependency graph. Each successor starts after the last predecessor's end day.
    public static ScheduledWork[] Arrange(WorkTask[] tasks, IEnumerable<WorkDelay> delays, IEnumerable<WorkDeadline> dates)
    {
        var index = tasks.ToDictionary(t => t.Id);
        var offsets = delays.GroupBy(d => d.TaskId).ToDictionary(g => g.Key, g => g.Sum(d => (long)d.Days));
        var contracts = dates.Where(d => d.Status == "approved")
            .GroupBy(d => d.MilestoneId).ToDictionary(g => g.Key, g => g.Last().Date);
        var following = tasks.SelectMany(t => t.Predecessors.Select(id => (Previous: id, Next: t.Id)))
            .ToLookup(pair => pair.Previous, pair => pair.Next);
        var waiting = tasks.ToDictionary(t => t.Id, t => t.Predecessors.Length);
        var ready = new Queue<WorkTask>(tasks.Where(t => t.Predecessors.Length == 0));
        var result = new Dictionary<Guid, ScheduledWork>();
        foreach (var task in tasks)
        {
            if (task.Earliest == default || task.Days <= 0 ||
                task.Predecessors.Distinct().Count() != task.Predecessors.Length)
                throw new CustomerException(CustomerError.Invalid);
            if (task.Predecessors.Any(id => !index.ContainsKey(id))) throw new CustomerException(CustomerError.NotFound);
        }
        while (ready.TryDequeue(out var task))
        {
            long first = task.Earliest.DayNumber;
            foreach (var id in task.Predecessors)
            {
                var parent = result[id];
                if (task.Done && !parent.Task.Done) throw new CustomerException(CustomerError.Conflict);
                first = Math.Max(first, parent.End.DayNumber + 1L);
            }
            var shift = offsets.GetValueOrDefault(task.Id);
            first += shift;
            var last = first + task.Days - 1;
            if (shift < 0 || last > DateOnly.MaxValue.DayNumber) throw new CustomerException(CustomerError.Invalid);
            var end = DateOnly.FromDayNumber((int)last);
            DateOnly? deadline = contracts.TryGetValue(task.Id, out var date) ? date : null;
            result.Add(task.Id, new(task, DateOnly.FromDayNumber((int)first), end, (int)shift, deadline,
                end.DayNumber - deadline?.DayNumber));
            foreach (var id in following[task.Id])
                if (--waiting[id] == 0) ready.Enqueue(index[id]);
        }
        if (result.Count != tasks.Length) throw new CustomerException(CustomerError.Conflict);
        return result.Values.OrderBy(r => r.Start).ThenBy(r => r.Task.Id).ToArray();
    }
}
