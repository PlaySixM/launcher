param(
    [Parameter(Mandatory)][ValidateSet('Build only','Prerelease','Stable release')][string]$Mode,
    [string[]]$Tags = @()
)
$base = 'v0.2.47'
if ($Mode -eq 'Stable release') {
    if ($base -in $Tags) { throw "$base already exists. Refusing to replace it." }
    return $base
}

# RC1 was published as an immutable release and remains reserved after deletion.
$highest = 1
foreach ($tag in $Tags) {
    if ($tag -cmatch '^v0\.2\.47-rc([1-9][0-9]*)(?:-build\.[0-9]+)?$') {
        $highest = [Math]::Max($highest, [int]$Matches[1])
    }
}
return "$base-rc$($highest + 1)"
