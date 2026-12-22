namespace ChugHaul.Core
{
    public enum DispatchResult
    {
        Ok,
        NoTrain,
        NotAtStop,
        NotOnLine,
        SameStop,
        OverCapacity,
        NotInStock,
        NoLastOrder
    }
}
