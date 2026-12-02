using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

public sealed class DesignPlanValidationService
{
    public IReadOnlyList<DesignPlanStep> GetExecutionOrder(IEnumerable<DesignPlanStep> steps)
    {
        var stepList = steps?.ToList() ?? throw new ArgumentNullException(nameof(steps));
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
