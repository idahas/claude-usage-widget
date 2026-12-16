import type { Register } from 'claude-code'

// After each turn, and whenever a limit moves a whole point, save the plan
// limits where the taskbar widget reads them. Nothing leaves this computer.
export const register: Register = on => {
  on('session.measure', async ($, e, next) => {
    if (e.rateLimits.length > 0) {
      try {
        const home = await $.env.get('USERPROFILE')
        const updatedAt = await $.clock.now()
        await $.fs.write(
          `${home}/.claude/usage-widget/usage.json`,
          JSON.stringify({ updatedAt, limits: e.rateLimits }),
        )
      } catch {
        // The widget keeps its last reading; a session is never disturbed.
      }
    }
    return next(e)
  })
}
