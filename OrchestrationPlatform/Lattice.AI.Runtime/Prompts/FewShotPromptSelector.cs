using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Conversation;
using Lattice.AI.Runtime.Contracts.Requests;

namespace Lattice.AI.Runtime.Prompts;

public static class FewShotPromptSelector
{
    public static IReadOnlyList<FewShotPromptExample> Select(
        FewShotPromptSet promptSet,
        ImpactQuestionType questionType,
        ConversationTurnType turnType,
        ContextPackage context)
    {
        if (turnType == ConversationTurnType.FollowUpExplanation)
        {
            return promptSet.SelectFor(FewShotPromptIntent.FollowUpExplanation);
        }

        if (context.SourceEvidencePassages.Count > 0 &&
            context.Claims.Count == 0 &&
            context.EngineeringFacts.Count == 0 &&
            context.ApplicationParticipation.Count == 0)
        {
            return promptSet.SelectFor(FewShotPromptIntent.SourceEvidenceExplanation);
        }

        if (questionType == ImpactQuestionType.InvestigationQuestion)
        {
            return promptSet.SelectFor(FewShotPromptIntent.InvestigationSummary);
        }

        return Array.Empty<FewShotPromptExample>();
    }
}
