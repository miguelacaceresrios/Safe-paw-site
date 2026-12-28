using Microsoft.AspNetCore.Mvc.RazorPages;
using SafePaw.Core;
using SafePaw.Web.Data;

namespace SafePaw.Web.Pages;

public sealed class IndexModel(
    ClinicStore clinic, AppointmentStore appointments, ClinicClock clock, TimeProvider time) : PageModel
{
    private ILookup<int, ShiftRow> _shifts = null!;

    public IReadOnlyList<Service> Services { get; private set; } = [];
    public IReadOnlyList<Vet> Vets { get; private set; } = [];
    public List<NextSlot> Next { get; } = [];

    public async Task OnGetAsync()
    {
        Services = await clinic.ServicesAsync(onlyActive: true);
        Vets = await clinic.VetsAsync(onlyActive: true);
        _shifts = (await clinic.ShiftsAsync()).ToLookup(shift => shift.VetId);

        if (Services.Count == 0)
        {
            return;
        }

        var yesterday = clock.DayOf(time.GetUtcNow().UtcDateTime).AddDays(-1);
        foreach (var vet in Vets.Take(4))
        {
            if (await appointments.NextDayWithSlotsAsync(Services[0].Id, vet.Id, yesterday) is { } day)
            {
                var slots = await appointments.FreeSlotsAsync(Services[0].Id, vet.Id, day);
                if (slots.Count > 0)
                {
                    Next.Add(new NextSlot(vet, Services[0].Id, day, slots[0]));
                }
            }
        }

        Next.Sort((a, b) => a.StartsAt.CompareTo(b.StartsAt));
    }

    /// <summary>Junta los días seguidos con el mismo horario: «Lunes a viernes».</summary>
    public IEnumerable<HoursLine> Hours(int vetId)
    {
        var days = _shifts[vetId]
            .GroupBy(shift => shift.Weekday)
            .Select(group => (
                Order: (group.Key + 6) % 7,
                group.Key,
                Text: string.Join(" y ", group.Select(s =>
                    $"{ClinicFormat.Minutes(s.StartMinute)} – {ClinicFormat.Minutes(s.EndMinute)}"))))
            .OrderBy(day => day.Order)
            .ToList();

        for (var first = 0; first < days.Count;)
        {
            var last = first;
            while (last + 1 < days.Count && days[last + 1].Order == days[last].Order + 1 && days[last + 1].Text == days[first].Text)
            {
                last++;
            }

            var name = ClinicFormat.Weekday(days[first].Key);
            if (last > first)
            {
                name += (last == first + 1 ? " y " : " a ") + ClinicFormat.Weekday(days[last].Key).ToLowerInvariant();
            }

            yield return new HoursLine(name, days[first].Text);
            first = last + 1;
        }
    }

    public sealed record NextSlot(Vet Vet, int ServiceId, DateOnly Day, DateTime StartsAt);

    public sealed record HoursLine(string Days, string Hours);
}
