import { PREF_KEYS, readPref, writePref } from './localPrefs'

export function readCurrentCompanyId() {
  return readPref(PREF_KEYS.currentCompanyId) ?? undefined
}

export function writeCurrentCompanyId(companyId: string) {
  writePref(PREF_KEYS.currentCompanyId, companyId)
}

/**
 * 公司信息页下拉框里的「无公司」：没绑公司的订单。不是真的公司 id，不写进当前公司
 * （派给调度等地方用的是真公司），接口里不传 companyId 就是无公司。
 */
export const NO_COMPANY_ID = 'none'

const NO_COMPANY_KEY = 'trailink.company.noCompany'

/** 这个标签页里公司信息页是不是停在「无公司」：从调度台点返回回来时还停在这里。 */
export function readNoCompanySelected() {
  try {
    return window.sessionStorage.getItem(NO_COMPANY_KEY) === '1'
  } catch {
    return false
  }
}

export function writeNoCompanySelected(selected: boolean) {
  try {
    if (selected) {
      window.sessionStorage.setItem(NO_COMPANY_KEY, '1')
    } else {
      window.sessionStorage.removeItem(NO_COMPANY_KEY)
    }
  } catch {
    // 存不了就回到默认的公司，不影响使用。
  }
}
