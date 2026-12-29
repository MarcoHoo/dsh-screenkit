import { h } from '../react.js'
import { SETTINGS } from '../../config/settings.js'
import { SCREENSHOT_TEXT_FONT_FAMILIES, SCREENSHOT_TEXT_FONT_FAMILY_OPTIONS } from '../fonts.js'
import { DraftRow } from '../components/DraftRow.js'
import { PinCurveEditor } from '../components/PinCurveEditor.js'
import { PinDissolveEditor } from '../components/PinDissolveEditor.js'
import { SelectRow } from '../components/SelectRow.js'
import { SegmentedRow } from '../components/SegmentedRow.js'
import { Switch } from '../components/Switch.js'
import { PinSettings } from './PinSettings.js'

export function ScreenshotSettings({ value, t, disabled, setField, setFields, commitInteger, hotkeyRow, directories, retention }) {
  const screenshotTextFontOptions = SCREENSHOT_TEXT_FONT_FAMILIES.includes(value.screenshotTextFontFamily)
    ? SCREENSHOT_TEXT_FONT_FAMILY_OPTIONS
    : [{ value: value.screenshotTextFontFamily, label: value.screenshotTextFontFamily }, ...SCREENSHOT_TEXT_FONT_FAMILY_OPTIONS]
  return h('section', { className: 'dsh-screenkit-group', 'aria-labelledby': 'dsh-screenkit-screenshot-title' },
    h('h3', { id: 'dsh-screenkit-screenshot-title', className: 'dsh-screenkit-groupTitle' }, t('groupScreenshot')),
    h('div', { className: 'dsh-screenkit-card' },
      h(Switch, {
        label: t('screenshotEnabledLabel'), hint: t('screenshotEnabledHint'), checked: value.screenshotEnabled, disabled,
        onChange: (next) => { void setField('screenshotEnabled', next) },
      }),
      hotkeyRow('screenshotHotkey', t('screenshotHotkeyHint')),
      hotkeyRow('pinHotkey', t('pinHotkeyHint')),
      hotkeyRow('pinPreviewHotkey', t('pinPreviewHotkeyHint')),
      h(SegmentedRow, {
        label: t('pinPreviewInfoLabel'), hint: t('pinPreviewInfoHint'), value: value.pinPreviewInfo, disabled,
        options: [
          { value: 'none', label: t('pinPreviewInfoNone') },
          { value: 'index', label: t('pinPreviewInfoIndex') },
          { value: 'index-time', label: t('pinPreviewInfoTime') },
        ],
        onChange: next => { void setField('pinPreviewInfo', next) },
      }),
      hotkeyRow('pinClickThroughHotkey', t('pinClickThroughHotkeyHint')),
      h(Switch, {
        label: t('screenshotAutoCopyLabel'), hint: t('screenshotAutoCopyHint'), checked: value.screenshotAutoCopy, disabled,
        onChange: (next) => { void setField('screenshotAutoCopy', next) },
      }),
      h(DraftRow, {
        label: t('screenshotStrokeWidthLabel'), hint: t('screenshotStrokeWidthHint'),
        value: String(value.screenshotStrokeWidth), placeholder: t('screenshotStrokeWidthPlaceholder'),
        disabled, maxLength: SETTINGS.screenshotStrokeWidth.inputLength, inputClass: 'is-number', ariaLabel: t('screenshotStrokeWidthLabel'),
        onCommit: commitInteger('screenshotStrokeWidth', 'screenshotStrokeWidthInvalid'),
      }),
      h(DraftRow, {
        label: t('screenshotTextFontSizeLabel'), hint: t('screenshotTextFontSizeHint'),
        value: String(value.screenshotTextFontSize), placeholder: t('screenshotTextFontSizePlaceholder'),
        disabled, maxLength: SETTINGS.screenshotTextFontSize.inputLength, inputClass: 'is-number', ariaLabel: t('screenshotTextFontSizeLabel'),
        onCommit: commitInteger('screenshotTextFontSize', 'screenshotTextFontSizeInvalid'),
      }),
      h(SelectRow, {
        label: t('screenshotTextFontFamilyLabel'), hint: t('screenshotTextFontFamilyHint'),
        value: value.screenshotTextFontFamily, options: screenshotTextFontOptions, disabled,
        onChange: (next) => { void setField('screenshotTextFontFamily', next) },
      }),
      h(PinSettings, { value, disabled, t, directories, retention })),
    h(PinCurveEditor, { value, disabled, t, setFields }),
    h(PinDissolveEditor, { value, disabled, t, setFields }))
}
