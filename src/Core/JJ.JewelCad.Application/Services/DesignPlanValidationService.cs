using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

public sealed class DesignPlanValidationService
{
    public IReadOnlyList<DesignPlanStep> GetExecutionOrder(IEnumerable<DesignPlanStep> steps)
    {
        var stepList = steps?.Take(501).ToList() ?? throw new ArgumentNullException(nameof(steps));
        if (stepList.Count is < 1 or > 500 || stepList.Any(step => step is null))
            throw new DomainValidationException("A plan requires 1–500 non-null steps.", nameof(steps));
        if (stepList.Select(step => step.StepId).Distinct(StringComparer.Ordinal).Count() != stepList.Count)
            throw new DomainValidationException("Plan step identities must be unique.", nameof(steps));
        var byId = stepList.ToDictionary(x => x.StepId, StringComparer.Ordinal);
        var state = new Dictionary<string, int>(StringComparer.Ordinal);
        var output = new List<DesignPlanStep>(stepList.Count);

        foreach (var step in stepList)
        {
            Visit(step);
        }

        return output.AsReadOnly();

        void Visit(DesignPlanStep step)
        {
            if (state.TryGetValue(step.StepId, out var current))
            {
                if (current == 1)
                {
                    throw new DomainValidationException("Design plan dependencies contain a cycle.", nameof(steps));
                }

                if (current == 2)
                {
                    return;
                }
            }

            state[step.StepId] = 1;
            foreach (var dependencyId in step.DependsOn)
            {
                if (!byId.TryGetValue(dependencyId, out var dependency))
                {
                    throw new DomainValidationException("Design plan dependency does not exist.", nameof(steps));
                }

                Visit(dependency);
            }

            state[step.StepId] = 2;
            output.Add(step);
        }
    }
}
