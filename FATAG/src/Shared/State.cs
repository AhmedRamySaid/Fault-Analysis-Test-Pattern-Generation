namespace FATAG.Shared
{
    public enum State
    {
        Low, High, Unknown
    }

    public static class Logic
    {
        public static State Not(State v) => v switch
        {
            State.Low => State.High,
            State.High => State.Low,
            _ => State.Unknown
        };

        public static State And(IEnumerable<State> v) =>
            v.Contains(State.Low) ? State.Low :
            v.Contains(State.Unknown) ? State.Unknown : State.High;

        public static State Or(IEnumerable<State> v) =>
            v.Contains(State.High) ? State.High :
            v.Contains(State.Unknown) ? State.Unknown : State.Low;

        public static State Xor(IEnumerable<State> v) =>
            v.Contains(State.Unknown) ? State.Unknown :
            v.Count(s => s == State.High) % 2 == 1 ? State.High : State.Low;
    }
}