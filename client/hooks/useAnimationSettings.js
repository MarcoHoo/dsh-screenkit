import { useEffect, useRef, useState } from '../react.js'

// A drag updates the local draft only. Queue the final value,
// merging rapid edits from different controls during an earlier host write.
export function useAnimationSettings(value, disabled, setFields) {
  const [local, setLocal] = useState(null)
  const [draft, setDraft] = useState(null)
  const [replay, setReplay] = useState(0)
  const saving = useRef(false)
  const pending = useRef(null)
  async function change(next, commit = true) {
    if (disabled) return
    if (!commit) { setDraft(next); return }
    setDraft(null)
    setLocal(current => ({ ...current, ...next }))
    setReplay(n => n + 1)
    pending.current = { ...pending.current, ...next }
    if (saving.current) return
    saving.current = true
    try {
      while (pending.current !== null) {
        const current = pending.current
        pending.current = null
        await setFields(current)
      }
    } finally {
      saving.current = false
      setLocal(null)
    }
  }
  useEffect(() => {
    if (disabled) {
      pending.current = null
      setDraft(null)
      setLocal(null)
    }
  }, [disabled])
  return { settings: { ...value, ...local, ...draft }, draft, change, replay }
}
