(() => {
  const base = 'https://github.com/yesir01/DeskGrid/releases'
  const button = document.querySelector('.cta.mac')
  const info = document.querySelector('#mac-release')
  const label = document.querySelector('#mac-version')
  const current = label.textContent.split(' ')[1]
  async function refresh() {
    let newest = current
    let result
    for (let page = 1; ; page++) {
      const response = await fetch('https://api.github.com/repos/yesir01/DeskGrid/releases?per_page=100&page=' + page,
        {cache: 'no-cache', signal: AbortSignal.timeout(10000)})
      if (!response.ok) return
      const releases = await response.json()
      for (const release of releases) {
        if (release.draft || release.prerelease) continue
        const tag = release.tag_name
        const match = /^v(\d+\.\d+\.\d+)(?:-macos)?$/.exec(tag) || /^macos-v(\d+\.\d+\.\d+)$/.exec(tag)
        if (!match || match[1].localeCompare(newest, 'en', {numeric: true}) <= 0) continue
        const name = 'DeskGrid-macOS-' + match[1] + '-arm64.dmg'
        if (!release.assets.some(asset => asset.name === name && asset.state === 'uploaded')) continue
        newest = match[1]
        result = {tag, name}
      }
      if (releases.length < 100) break
    }
    if (result) {
      button.href = base + '/download/' + result.tag + '/' + result.name
      info.href = base + '/tag/' + result.tag
      label.textContent = 'macOS ' + newest
    }
  }
  // The HTML fallback also works offline, without scripts, and on API rate limits.
  refresh().catch(() => {})
})()
