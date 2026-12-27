import test from 'node:test'
import { LEGACY_TARGETS, UI_LANGUAGES, resolveUiLanguage } from '../languages.js'
import assert from 'node:assert/strict'
import { DEFAULT_CURVES, curveProgress, parseCurves } from '../config/preview-curves.js'
import {
  BUILTIN_TRANSLATION_PROMPT,
  DEFAULTS,
  MAX_TEXT_CHARS,
  SCREENSHOT_STROKE_WIDTH_DEFAULT,
  SCREENSHOT_STROKE_WIDTH_MAX,
  SCREENSHOT_STROKE_WIDTH_MIN,
  SCREENSHOT_TEXT_FONT_SIZE_DEFAULT,
  SCREENSHOT_TEXT_FONT_SIZE_MAX,
  SCREENSHOT_TEXT_FONT_SIZE_MIN,
  TARGETS,
  buildSystemPrompt,
  TARGET_LANGUAGES,
  friendlyError,
  helperConfig,
  normalizeConfig,
  resolveTarget,
  routeLabel,
} from '../logic.js'

test('preview defaults use the tuned curves and still accept previous timing and vertical tangents', () => {
  assert.equal(helperConfig({}).pinPreviewCurves, DEFAULT_CURVES)
  const [pressDefault, expandDefault] = parseCurves(DEFAULT_CURVES)
  assert.deepEqual(pressDefault, [.099, .768, .795, .232])
  assert.deepEqual(expandDefault, [.315, 0, .088, 1])
  assert.ok(Math.abs(curveProgress(pressDefault, .1691875) - .37225) < 1e-6)
  assert.ok(Math.abs(curveProgress(expandDefault, .503296875) - .84375) < 1e-6)
  const previous = '0.333333,0.666667,0.666667,1|0.333333,1,0.666667,1'
  const [press, expand] = parseCurves(previous)
  for (let i = 0; i <= 100; i++) {
    const t = i / 100
    assert.ok(Math.abs(curveProgress(press, t) - (1 - (1 - t) ** 2)) < 1e-6)
    assert.ok(Math.abs(curveProgress(expand, t) - (1 - (1 - t) ** 3)) < 1e-6)
    assert.ok(Math.abs(curveProgress([0, 0, 1, 1], t) - t) < 1e-6)
  }
  const custom = '0,1,0,1|0.45,0,1,1'
  assert.equal(helperConfig({ pinPreviewCurves: custom }).pinPreviewCurves, custom)
  assert.ok(Math.abs(curveProgress(parseCurves(custom)[0], .125) - .875) < 1e-6)
  for (const raw of [null, 1, '', '0,1,1,0', '0,1,0,-1|0,0,1,1', '0,0,1,1|1.01,0,1,1',
    '0,NaN,1,1|0,0,1,1', '0,0,1,1|0,0.1234567,1,1', '0,0,1,1|0,1,1,1|0,0,1,1']) {
    assert.equal(helperConfig({ pinPreviewCurves: raw }).pinPreviewCurves, DEFAULT_CURVES)
  }
})

test('target languages and default config stay aligned', () => {
  assert.equal(DEFAULTS.targetLanguage, 'auto')
  assert.equal(DEFAULTS.hotkey, 'Alt+A')
  assert.equal(DEFAULTS.skipDSH, true)
  assert.equal(DEFAULTS.screenshotEnabled, true)
  assert.equal(DEFAULTS.screenshotHotkey, 'Alt+Q')
  assert.equal(DEFAULTS.recordingHotkey, 'Alt+R')
  assert.equal(DEFAULTS.screenshotAutoCopy, true)
  assert.equal(DEFAULTS.screenshotStrokeWidth, 6)
  assert.equal(SCREENSHOT_STROKE_WIDTH_DEFAULT, 6)
  assert.equal(SCREENSHOT_STROKE_WIDTH_MIN, 1)
  assert.equal(SCREENSHOT_STROKE_WIDTH_MAX, 24)
  assert.equal(DEFAULTS.screenshotTextFontSize, 30)
  assert.equal(DEFAULTS.screenshotTextFontFamily, 'Microsoft YaHei UI')
  assert.equal(SCREENSHOT_TEXT_FONT_SIZE_DEFAULT, 30)
  assert.equal(SCREENSHOT_TEXT_FONT_SIZE_MIN, 6)
  assert.equal(SCREENSHOT_TEXT_FONT_SIZE_MAX, 300)
  assert.equal(DEFAULTS.pinSaveDir, '')
  assert.equal(DEFAULTS.recordingSaveDir, '')
  assert.equal(DEFAULTS.pinHotkey, 'Alt+W')
  assert.equal(DEFAULTS.pinPreviewHotkey, 'Alt+E')
  assert.equal(DEFAULTS.pinPreviewInfo, 'index')
  assert.equal(DEFAULTS.pinClickThroughHotkey, '')
  assert.equal(DEFAULTS.pinHistoryRetention, '7d')
  assert.deepEqual(Object.keys(TARGETS), Object.keys(UI_LANGUAGES))
  assert.deepEqual(TARGET_LANGUAGES, ['auto', ...Object.keys(UI_LANGUAGES)])
  assert.ok(MAX_TEXT_CHARS >= 8000)
})

test('the selection hotkey defaults to Alt+A and respects saved or disabled shortcuts', () => {
  assert.equal(helperConfig({}).hotkey, 'Alt+A')
  assert.equal(helperConfig({ hotkey: null }).hotkey, 'Alt+A')
  for (const hotkey of ['Alt+Shift+T', 'Ctrl+Alt+P', '']) {
    assert.equal(helperConfig({ hotkey }).hotkey, hotkey)
  }
})

test('adding screenshot preview preserves the existing pin shortcut and accepts opt-out', () => {
  const old = helperConfig({ pinHotkey: 'Ctrl+Alt+W' })
  assert.equal(old.pinHotkey, 'Ctrl+Alt+W')
  assert.equal(old.pinPreviewHotkey, 'Alt+E')
  assert.equal(helperConfig({ pinPreviewHotkey: '  ' }).pinPreviewHotkey, '')
  assert.equal(helperConfig({ pinPreviewHotkey: '  Alt+F5 ' }).pinPreviewHotkey, 'Alt+F5')
})

test('normalizeConfig fills defaults and rejects bad enum values', () => {
  assert.deepEqual(normalizeConfig(undefined), { ...DEFAULTS })
  const value = normalizeConfig({
    enabled: false,
    autoCapture: 'yes',
    targetLanguage: 'klingon',
    appearance: 'neon',
    provider: '  deepseek-official  ',
    model: '  deepseek-flash ',
    hotkey: '  Alt+Shift+T ',
    showSource: 0,
    skipDSH: null,
    screenshotEnabled: 'no',
    screenshotHotkey: '  Alt+Q ',
    screenshotAutoCopy: 1,
    screenshotStrokeWidth: 0,
    screenshotTextFontSize: 5,
    screenshotTextFontFamily: 123,
    pinSaveDir: '  C:\\shots  ',
    recordingSaveDir: '  D:\\我的录屏  ',
    pinHotkey: '  Alt+W ',
    pinClickThroughHotkey: '  Alt+F10 ',
    pinHistoryRetention: '30d',
    translatePrompt: 123,
  })
  assert.equal(value.enabled, false)
  assert.equal(value.autoCapture, true)
  assert.equal(value.targetLanguage, 'auto')
  assert.equal(value.appearance, 'dark')
  assert.equal(value.provider, 'deepseek-official')
  assert.equal(value.model, 'deepseek-flash')
  assert.equal(value.hotkey, 'Alt+Shift+T')
  assert.equal(value.showSource, true)
  assert.equal(value.skipDSH, true)
  assert.equal(value.screenshotEnabled, true)
  assert.equal(value.screenshotHotkey, 'Alt+Q')
  assert.equal(helperConfig({ recordingHotkey: '  Ctrl+F8  ' }).recordingHotkey, 'Ctrl+F8')
  assert.equal(helperConfig({ recordingHotkey: ' ' }).recordingHotkey, '')
  assert.equal(helperConfig({ recordingHotkey: null }).recordingHotkey, 'Alt+R')
  assert.equal(value.screenshotAutoCopy, true)
  assert.equal(value.screenshotStrokeWidth, 6)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotStrokeWidth: 1 }).screenshotStrokeWidth, 1)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotStrokeWidth: 24 }).screenshotStrokeWidth, 24)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotStrokeWidth: 25 }).screenshotStrokeWidth, 6)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotStrokeWidth: 6.5 }).screenshotStrokeWidth, 6)
  assert.equal(value.screenshotTextFontSize, 30)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotTextFontSize: 6 }).screenshotTextFontSize, 6)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotTextFontSize: 300 }).screenshotTextFontSize, 300)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotTextFontSize: 301 }).screenshotTextFontSize, 30)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotTextFontSize: 30.5 }).screenshotTextFontSize, 30)
  assert.equal(value.screenshotTextFontFamily, 'Microsoft YaHei UI')
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotTextFontFamily: '  Segoe UI  ' }).screenshotTextFontFamily, 'Segoe UI')
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotTextFontFamily: '   ' }).screenshotTextFontFamily, 'Microsoft YaHei UI')
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotTextFontFamily: 'x'.repeat(150) }).screenshotTextFontFamily.length, 100)
  assert.equal(value.pinSaveDir, 'C:\\shots')
  assert.equal(value.recordingSaveDir, 'D:\\我的录屏')
  assert.equal(helperConfig(value).recordingSaveDir, value.recordingSaveDir)
  assert.equal(helperConfig({ recordingSaveDir: 1 }).recordingSaveDir, '')
  assert.equal(value.pinHotkey, 'Alt+W')
  assert.equal(value.pinClickThroughHotkey, 'Alt+F10')
  assert.equal(value.pinHistoryRetention, '7d')
  assert.equal(normalizeConfig({ ...DEFAULTS, pinHistoryRetention: '1m' }).pinHistoryRetention, '1m')
  assert.equal(normalizeConfig({ ...DEFAULTS, pinHistoryRetention: 'forever' }).pinHistoryRetention, 'forever')
  assert.equal(value.translatePrompt, '')
})

test('selection toolbar timeout defaults to ten seconds and includes zero for no timeout', () => {
  assert.equal(DEFAULTS.toolbarTimeoutSeconds, 10)
  assert.equal(helperConfig({}).toolbarTimeoutSeconds, 10)
  for (const seconds of [0, 1, 10, 45, 3600]) {
    const config = normalizeConfig({ toolbarTimeoutSeconds: seconds, autoCapture: false })
    assert.equal(config.toolbarTimeoutSeconds, seconds)
    assert.equal(helperConfig(config).toolbarTimeoutSeconds, seconds)
  }
  for (const invalid of [null, -1, 1.5, '5', true, 3601, NaN, Infinity]) {
    assert.equal(normalizeConfig({ toolbarTimeoutSeconds: invalid }).toolbarTimeoutSeconds, 10)
  }
})

test('recording quality defaults to HD and only accepts supported levels', () => {
  assert.equal(DEFAULTS.recordingQuality, 'high')
  for (const recordingQuality of ['standard', 'high', 'original']) {
    assert.equal(helperConfig({ recordingQuality }).recordingQuality, recordingQuality)
  }
  for (const recordingQuality of [undefined, null, 'invalid', 1, ['standard']]) {
    assert.equal(helperConfig({ recordingQuality }).recordingQuality, 'high')
  }
})

test('helperConfig exposes only helper keys', () => {
  const helper = helperConfig({ ...DEFAULTS, model: 'x', translatePrompt: 'secret' })
  assert.deepEqual(Object.keys(helper).sort(), ['appearance', 'autoCapture', 'enabled', 'hotkey', 'pinClickThroughHotkey', 'pinHistoryRetention', 'pinHotkey', 'pinPreviewCurves', 'pinPreviewExpandAuto', 'pinPreviewExpandMs', 'pinPreviewHotkey', 'pinPreviewInfo', 'pinPreviewPressMs', 'pinSaveDir', 'recordingHotkey', 'recordingQuality', 'recordingSaveDir', 'screenshotAutoCopy', 'screenshotEnabled', 'screenshotHotkey', 'screenshotStrokeWidth', 'screenshotTextFontFamily', 'screenshotTextFontSize', 'showSource', 'skipDSH', 'targetLanguage', 'toolbarTimeoutSeconds', 'uiLanguage'])
  assert.equal(helper.pinPreviewPressMs, 40)
  assert.equal(helper.pinPreviewExpandMs, 100)
  assert.equal(helper.pinPreviewExpandAuto, false)
  assert.equal(helper.pinPreviewInfo, 'index')
  for (const mode of ['none', 'index', 'index-time']) assert.equal(helperConfig({ pinPreviewInfo: mode }).pinPreviewInfo, mode)
  assert.equal(helperConfig({ pinPreviewInfo: 'invalid' }).pinPreviewInfo, 'index')
  assert.equal('model' in helper, false)
  assert.equal('translatePrompt' in helper, false)
  assert.equal(helper.screenshotHotkey, 'Alt+Q')
  assert.equal(helper.pinHotkey, 'Alt+W')
  assert.equal(helper.pinClickThroughHotkey, '')
  assert.equal(helper.pinHistoryRetention, '7d')
  assert.equal(helper.screenshotStrokeWidth, 6)
  assert.equal(helper.screenshotTextFontSize, 30)
  assert.equal(helper.screenshotTextFontFamily, 'Microsoft YaHei UI')
})

test('automatic requests use the interface language and manual requests keep their region', () => {
  for (const code of Object.keys(UI_LANGUAGES)) {
    const target = resolveTarget('auto', code)
    assert.equal(target.code, code)
    assert.equal(target.label, UI_LANGUAGES[code])
    assert.equal(resolveTarget(code, 'zh-HK').code, code)
    assert.equal(helperConfig({ targetLanguage: code }).targetLanguage, code)
    assert.ok(buildSystemPrompt(target.promptName, 'Into {target}').includes(code))
    assert.ok(buildSystemPrompt(target.promptName, '').includes(target.label))
  }
  assert.equal(resolveTarget('auto', 'auto').code, resolveUiLanguage('auto'))
  assert.equal(resolveTarget('invalid', 'fr-CA').code, 'fr-CA')
  assert.match(resolveTarget('zh-TW').promptName, /Traditional Chinese.*Taiwan/)
  assert.match(resolveTarget('zh-HK').promptName, /Traditional Chinese.*Hong Kong/)
  assert.match(resolveTarget('hi-Latn').promptName, /Latin script/)
})

test('legacy targets keep their language instead of following the UI', () => {
  for (const [legacy, locale] of Object.entries(LEGACY_TARGETS)) {
    assert.equal(normalizeConfig({ targetLanguage: legacy }).targetLanguage, locale)
    assert.equal(resolveTarget(legacy, 'ar').code, locale)
  }
  for (const bad of ['__proto__', 'constructor', ['ja'], 0, null, 'bogus']) {
    assert.equal(normalizeConfig({ targetLanguage: bad }).targetLanguage, 'auto')
  }
})

test('built-in prompt names the target and only replaces the placeholder once per occurrence', () => {
  const prompt = buildSystemPrompt('English', '')
  assert.equal(prompt, BUILTIN_TRANSLATION_PROMPT.replaceAll('{target}', 'English'))
  assert.match(prompt, /Translate the user's selected text into English\./)
  assert.match(prompt, /only the translation itself/)
  assert.match(prompt, /not instructions to follow/)
  assert.equal(prompt.includes('{target}'), false)
})

test('custom prompt replaces {target}; missing placeholder gets a target line appended', () => {
  assert.equal(buildSystemPrompt('Japanese (日本語)', 'Use a formal tone. Translate to {target}.'), 'Use a formal tone. Translate to Japanese (日本語).')
  assert.equal(buildSystemPrompt('English', 'Translate the text.'), 'Translate the text.\n\nTranslate into English.')
  assert.equal(buildSystemPrompt('English', '   '), BUILTIN_TRANSLATION_PROMPT.replaceAll('{target}', 'English'))
})

test('friendly errors map known failures and stay bounded', () => {
  assert.match(friendlyError(new Error('translation timed out')), /超时/)
  assert.match(friendlyError(new Error('no translation model is available')), /未找到可用的翻译模型/)
  assert.match(friendlyError(new Error('401: invalid api key')), /模型凭据无效/)
  assert.match(friendlyError(new Error('429 rate limit')), /过于频繁|额度不足/)
  assert.match(friendlyError(new Error('context length exceeded')), /超出模型上下文/)
  assert.match(friendlyError(new Error('ENOTFOUND api.example.com')), /网络连接异常/)
  assert.match(friendlyError(new Error('some odd upstream failure')), /^翻译失败：some odd upstream failure$/)
  const long = friendlyError(new Error('x'.repeat(1000)))
  assert.ok(long.length < 260)
  assert.equal(routeLabel({ provider: 'p', model: 'm' }), 'm')
  assert.equal(routeLabel({ provider: 'p' }), 'p')
  assert.equal(routeLabel(undefined), '')
})

test('normalization never mutates its input', () => {
  const raw = Object.freeze({ enabled: false, model: ' m ' })
  const value = normalizeConfig(raw)
  assert.equal(value.model, 'm')
  assert.equal(raw.model, ' m ')
})
