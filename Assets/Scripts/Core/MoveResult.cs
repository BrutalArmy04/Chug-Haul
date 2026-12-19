namespace ChugHaul.Core
{
    public enum MoveResult
    {
        Ok,
        NoTrain,
        SameLine,
        NotAtStop,
        NotEmpty,
        NotOnTargetLine,
        TargetNotActive,
        TargetHasTrain
    }
}
