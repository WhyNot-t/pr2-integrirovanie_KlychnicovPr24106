$ErrorActionPreference = 'Stop'

$password = Read-Host 'New password for admin (at least 8 characters)' -AsSecureString
$confirmation = Read-Host 'Repeat the new password' -AsSecureString

if ($password.Length -lt 8) {
    throw 'Use at least 8 characters.'
}

$passwordBuffer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($password)
$confirmationBuffer = [IntPtr]::Zero
try {
    $confirmationBuffer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($confirmation)
    $plain = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($passwordBuffer)
    $repeated = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($confirmationBuffer)
    if (-not [string]::Equals($plain, $repeated, [StringComparison]::Ordinal)) {
        throw 'Passwords do not match.'
    }

    $salt = New-Object byte[] 16
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $random.GetBytes($salt)
    }
    finally {
        $random.Dispose()
    }

    $derive = [Security.Cryptography.Rfc2898DeriveBytes]::new(
        $plain, $salt, 600000, [Security.Cryptography.HashAlgorithmName]::SHA256
    )
    try {
        $hash = $derive.GetBytes(32)
    }
    finally {
        $derive.Dispose()
    }
}
finally {
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($passwordBuffer)
    if ($confirmationBuffer -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($confirmationBuffer)
    }
    $plain = $null
    $repeated = $null
    $password.Dispose()
    $confirmation.Dispose()
}

$saltHex = [BitConverter]::ToString($salt).Replace('-', '').ToLowerInvariant()
$hashHex = [BitConverter]::ToString($hash).Replace('-', '').ToLowerInvariant()

@"
UPDATE app_user AS u
SET password_hash = decode('$hashHex', 'hex'),
    salt = decode('$saltHex', 'hex')
WHERE u.login = 'admin'
  AND EXISTS (
    SELECT 1 FROM user_role AS r
    WHERE r.user_id = u.id AND r.role_code = 'admin'
  )
RETURNING u.login;
"@
