using GhostBus.Core.Tracking;
using Microsoft.Extensions.Options;

namespace GhostBus.Web;

/// <summary>Stops the application at start-up if a limit makes no sense, instead of giving strange results later.</summary>
internal sealed class TrackingOptionsValidator : IValidateOptions<TrackingOptions>
{
    public ValidateOptionsResult Validate(string? name, TrackingOptions options)
    {
        var errors = typeof(TrackingOptions).GetProperties()
            .Where(property => property.GetValue(options) switch
            {
                TimeSpan time => time <= TimeSpan.Zero,
                double number => number <= 0,
                int number => number <= 0,
                _ => false,
            })
            .Select(property => $"Tracking:{property.Name} must be more than zero.")
            .ToList();

        if (options.Area.MinLat >= options.Area.MaxLat || options.Area.MinLon >= options.Area.MaxLon)
        {
            errors.Add("Tracking:Area must have minimum values below its maximum values.");
        }

        if (options.OperatorMinShare > 1)
        {
            errors.Add("Tracking:OperatorMinShare must be 1 or less.");
        }

        if (options.VeryLateAfter <= options.LateAfter)
        {
            errors.Add("Tracking:VeryLateAfter must be more than LateAfter.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
