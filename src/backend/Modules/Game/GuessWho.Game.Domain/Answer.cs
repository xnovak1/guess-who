namespace GuessWho.Game.Domain;

/// <summary>What the game replies to a question. Only a correct name guess yields <see cref="Correct"/>.</summary>
public enum Answer
{
    Yes,
    No,
    DontKnow,
    Correct,
}

public enum GameStatus
{
    InProgress,
    Solved,
}
