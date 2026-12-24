namespace ClipPolish.Core;

/// <summary>
/// 全体の状態を1手ごとに積む「元に戻す」。
/// 注釈の図形を足すときは <typeparamref name="T"/> に並びを加えるだけで、戻し方は変えずに済む。
/// </summary>
public sealed class UndoStack<T>(T first)
{
    private readonly List<T> _states = [first];
    private int _at;

    public T Current => _states[_at];
    public bool CanUndo => _at > 0;
    public bool CanRedo => _at < _states.Count - 1;

    public void Push(T state)
    {
        _states.RemoveRange(_at + 1, _states.Count - _at - 1);
        _states.Add(state);
        _at++;
    }

    public bool Undo() => Go(-1);

    public bool Redo() => Go(1);

    private bool Go(int step)
    {
        var to = _at + step;
        if (to < 0 || to >= _states.Count)
        {
            return false;
        }

        _at = to;
        return true;
    }
}
