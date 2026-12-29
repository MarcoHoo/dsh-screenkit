using System.Collections.Generic;

namespace DshScreenKit
{
    internal sealed class AnnotationHistory
    {
        private const int Limit = 100;
        private readonly List<ScreenshotAnnotation> _document = new List<ScreenshotAnnotation>();
        private readonly List<Step> _undo = new List<Step>();
        private readonly Stack<Step> _redo = new Stack<Step>();

        // An inverse step edits one layer. It holds only detached marks, never
        // the live mark that may be moved again or a filtered screenshot.
        private sealed class Step
        {
            internal int Index;
            internal bool Remove;
            internal ScreenshotAnnotation Insert, RestoreFirst;
        }

        public AnnotationHistory() { Items = _document.AsReadOnly(); }

        public IList<ScreenshotAnnotation> Items { get; private set; }
        public int RedoCount { get { return _redo.Count; } }
        public int ReplacedIndex { get; private set; }
        public bool CanUndo { get { return _undo.Count != 0; } }
        public bool ContainsRedaction
        {
            get { return _document.Exists(a => a.Kind == ScreenshotTool.Mosaic || a.Kind == ScreenshotTool.Blur); }
        }

        private Step Apply(Step step)
        {
            ReplacedIndex = step.Remove && step.Insert != null ? step.Index : -1;
            var reverse = new Step { Index = step.Index, Remove = step.Insert != null };
            if (step.Remove)
            {
                reverse.Insert = _document[step.Index];
                reverse.Insert.InvalidateDrawing();
                _document.RemoveAt(step.Index);
            }
            if (step.Insert != null) _document.Insert(step.Index, step.Insert);

            // Undoing an append at the document limit also restores the
            // displaced bottom layer and the original indexes of older edits.
            if (step.RestoreFirst != null)
            {
                _document.Insert(0, step.RestoreFirst);
                reverse.Index++;
            }
            if (_document.Count > Limit)
            {
                reverse.RestoreFirst = _document[0];
                reverse.RestoreFirst.InvalidateDrawing();
                _document.RemoveAt(0);
                reverse.Index--;
            }
            return reverse;
        }

        private void Record(Step undo)
        {
            if (_undo.Count == Limit) _undo.RemoveAt(0);
            _undo.Add(undo);
            _redo.Clear();
        }

        public void Commit(ScreenshotAnnotation item)
        {
            Record(Apply(new Step { Index = _document.Count, Insert = item }));
        }

        public bool Delete(ScreenshotAnnotation item)
        {
            int index = _document.IndexOf(item);
            if (index < 0) return false;
            Record(Apply(new Step { Index = index, Remove = true }));
            return true;
        }

        // A live transform has already updated the document. Only its
        // pre-gesture state belongs on the undo stack.
        public bool RecordEdit(ScreenshotAnnotation item, ScreenshotAnnotation before)
        {
            int index = _document.IndexOf(item);
            if (index < 0 || AnnotationTransform.SameState(before, item)) return false;
            Record(new Step { Index = index, Remove = true, Insert = before });
            return true;
        }

        public int BeginTextEdit(ScreenshotAnnotation item)
        {
            int index = _document.IndexOf(item);
            if (index >= 0) _document.RemoveAt(index);
            return index;
        }

        public void CancelTextEdit(ScreenshotAnnotation item, int index)
        {
            _document.Insert(index, item);
        }

        public void CommitTextEdit(ScreenshotAnnotation original, int index, ScreenshotAnnotation replacement)
        {
            CancelTextEdit(original, index);
            if (replacement != null && AnnotationTransform.SameState(original, replacement)) return;
            Record(Apply(new Step { Index = index, Remove = true, Insert = replacement }));
        }

        public bool Undo()
        {
            if (!CanUndo) return false;
            int last = _undo.Count - 1;
            _redo.Push(Apply(_undo[last]));
            _undo.RemoveAt(last);
            return true;
        }

        public bool Redo()
        {
            if (_redo.Count == 0) return false;
            _undo.Add(Apply(_redo.Pop()));
            return true;
        }

        public bool Clear()
        {
            if (_document.Count == 0 && _redo.Count == 0 && !CanUndo) return false;
            _document.Clear();
            _undo.Clear();
            _redo.Clear();
            return true;
        }
    }
}
