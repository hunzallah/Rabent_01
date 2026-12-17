param(
    [Parameter()]
    [string] $BaseUrl = "http://localhost:5070",

    [Parameter()]
    [string] $AdminEmail = "admin@rabbent.com",

    [Parameter()]
    [string] $AdminPassword = $env:RABBENT_WEB_ADMIN_PASSWORD,

    [Parameter()]
    [string] $CustomerEmail = "",

    [Parameter()]
    [string] $CustomerPassword = "WebSmoke@12345!",

    [Parameter()]
    [switch] $SkipAuth
)

Add-Type -AssemblyName System.Net.Http

$script:failed = $false

function Assert-Check {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Name,

        [Parameter(Mandatory = $true)]
        [bool] $Condition,

        [Parameter()]
        [string] $Detail = ""
    )

    if ($Condition) {
        Write-Host "PASS $Name"
    }
    else {
        if ([string]::IsNullOrWhiteSpace($Detail)) {
            Write-Host "FAIL $Name"
        }
        else {
            Write-Host "FAIL $Name $Detail"
        }
        $script:failed = $true
    }
}

function Assert-Status {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Name,

        [Parameter(Mandatory = $true)]
        [int[]] $Expected,

        [Parameter(Mandatory = $true)]
        [object] $Response
    )

    $actual = [int] $Response.Status
    Assert-Check -Name $Name -Condition ($Expected -contains $actual) -Detail "status=$actual expected=$($Expected -join ', ') location=$($Response.Location)"
}

function Assert-Location {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Name,

        [Parameter(Mandatory = $true)]
        [string] $Expected,

        [Parameter(Mandatory = $true)]
        [object] $Response
    )

    $actual = [string] $Response.Location
    Assert-Check -Name $Name -Condition ($actual.StartsWith($Expected, [System.StringComparison]::OrdinalIgnoreCase)) -Detail "location=$actual expected=$Expected status=$($Response.Status)"
}

function New-WebSession {
    $handler = [System.Net.Http.HttpClientHandler]::new()
    $handler.UseCookies = $true
    $handler.CookieContainer = [System.Net.CookieContainer]::new()
    $handler.AllowAutoRedirect = $false

    $client = [System.Net.Http.HttpClient]::new($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(30)

    [pscustomobject]@{
        Client  = $client
        Handler = $handler
    }
}

function Invoke-WebOnce {
    param(
        [Parameter(Mandatory = $true)]
        [object] $Session,

        [Parameter(Mandatory = $true)]
        [string] $Path,

        [Parameter()]
        [string] $Method = "GET",

        [Parameter()]
        [object] $Form = $null
    )

    $uri = [Uri]::new(([Uri] $BaseUrl), $Path)
    $httpMethod = if ($Method -eq "POST") { [System.Net.Http.HttpMethod]::Post } else { [System.Net.Http.HttpMethod]::Get }
    $request = [System.Net.Http.HttpRequestMessage]::new($httpMethod, $uri)

    if ($null -ne $Form -and $Form.Count -gt 0) {
        $request.Content = [System.Net.Http.FormUrlEncodedContent]::new($Form)
    }

    $response = $null
    try {
        $response = $Session.Client.SendAsync($request).GetAwaiter().GetResult()
        $body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        $location = ""
        if ($null -ne $response.Headers.Location) {
            $location = $response.Headers.Location.ToString()
        }

        [pscustomobject]@{
            Status   = [int] $response.StatusCode
            Location = $location
            Body     = $body
        }
    }
    finally {
        if ($null -ne $response) {
            $response.Dispose()
        }
        $request.Dispose()
    }
}

function New-Form {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable] $Values
    )

    $form = [System.Collections.Generic.List[System.Collections.Generic.KeyValuePair[string, string]]]::new()
    foreach ($key in $Values.Keys) {
        $form.Add([System.Collections.Generic.KeyValuePair[string, string]]::new([string] $key, [string] $Values[$key]))
    }
    return ,$form
}

function Get-AntiforgeryToken {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Body
    )

    foreach ($input in [regex]::Matches($Body, "<input\b[^>]*>", [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)) {
        $tag = $input.Value
        if ($tag -notmatch 'name\s*=\s*["'']__RequestVerificationToken["'']') {
            continue
        }

        $value = [regex]::Match($tag, 'value\s*=\s*["'']([^"'']+)["'']', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
        if ($value.Success) {
            return [System.Net.WebUtility]::HtmlDecode($value.Groups[1].Value)
        }
    }

    throw "Antiforgery token was not found in the form page."
}

function Get-FormAndToken {
    param(
        [Parameter(Mandatory = $true)]
        [object] $Session,

        [Parameter(Mandatory = $true)]
        [string] $Path
    )

    $page = Invoke-WebOnce -Session $Session -Path $Path
    Assert-Status -Name "GET $Path" -Expected @(200) -Response $page
    $token = Get-AntiforgeryToken -Body $page.Body
    [pscustomobject]@{
        Page  = $page
        Token = $token
    }
}

function Submit-SignIn {
    param(
        [Parameter(Mandatory = $true)]
        [object] $Session,

        [Parameter(Mandatory = $true)]
        [string] $Email,

        [Parameter(Mandatory = $true)]
        [string] $Password,

        [Parameter()]
        [string] $ReturnUrl = ""
    )

    $formPage = Get-FormAndToken -Session $Session -Path "/login"
    $form = New-Form -Values @{
        __RequestVerificationToken = $formPage.Token
        email                      = $Email
        password                   = $Password
        returnUrl                  = $ReturnUrl
    }
    Invoke-WebOnce -Session $Session -Path "/auth/login" -Method POST -Form $form
}

$anonymousChecks = @(
    @{ Path = "/"; Expected = @(200) },
    @{ Path = "/shop"; Expected = @(200) },
    @{ Path = "/login"; Expected = @(200) },
    @{ Path = "/register"; Expected = @(200) },
    @{ Path = "/cart"; Expected = @(200, 302, 307) },
    @{ Path = "/wishlist"; Expected = @(200, 302, 307) },
    @{ Path = "/checkout"; Expected = @(200, 302, 307) },
    @{ Path = "/orders"; Expected = @(200, 302, 307) },
    @{ Path = "/account"; Expected = @(200, 302, 307) },
    @{ Path = "/admin"; Expected = @(200, 302, 307) }
)

foreach ($check in $anonymousChecks) {
    try {
        $request = [System.Net.WebRequest]::Create(([Uri]::new(([Uri] $BaseUrl), $check.Path)))
        $request.AllowAutoRedirect = $false
        $response = $null
        try {
            $response = $request.GetResponse()
            $status = [int] $response.StatusCode
        }
        catch [System.Net.WebException] {
            if ($_.Exception.Response -is [System.Net.HttpWebResponse]) {
                $status = [int] $_.Exception.Response.StatusCode
            }
            else {
                throw
            }
        }
        finally {
            if ($null -ne $response) {
                $response.Dispose()
            }
        }
        Assert-Check -Name "anonymous $($check.Path)" -Condition ($check.Expected -contains $status) -Detail "status=$status expected=$($check.Expected -join ', ')"
    }
    catch {
        Assert-Check -Name "anonymous $($check.Path)" -Condition $false -Detail $_.Exception.Message
    }
}

if ($SkipAuth) {
    Write-Host "SKIP authenticated Web flows (-SkipAuth supplied)"
}
else {
    if ([string]::IsNullOrWhiteSpace($CustomerEmail)) {
        $CustomerEmail = "web-smoke-$([Guid]::NewGuid().ToString('N').Substring(0, 16))@example.test"
    }

    $customer = New-WebSession
    try {
        $registerPage = Get-FormAndToken -Session $customer -Path "/register"
        $registerForm = New-Form -Values @{
            __RequestVerificationToken = $registerPage.Token
            fullName                  = "Web Smoke Customer"
            email                     = $CustomerEmail
            phone                     = "03001234567"
            password                  = $CustomerPassword
            returnUrl                 = "/account"
        }
        $registered = Invoke-WebOnce -Session $customer -Path "/auth/register" -Method POST -Form $registerForm
        Assert-Status -Name "POST /auth/register" -Expected @(302) -Response $registered
        Assert-Location -Name "register redirect" -Expected "/account" -Response $registered

        $account = Invoke-WebOnce -Session $customer -Path "/account"
        Assert-Status -Name "registered account page" -Expected @(200) -Response $account
        Assert-Check -Name "registered account identity" -Condition ($account.Body -like "*$CustomerEmail*") -Detail "email=$CustomerEmail"

        foreach ($path in @("/cart", "/wishlist", "/checkout", "/orders")) {
            $response = Invoke-WebOnce -Session $customer -Path $path
            Assert-Status -Name "customer $path" -Expected @(200) -Response $response
        }

        $customerAdmin = Invoke-WebOnce -Session $customer -Path "/admin"
        Assert-Status -Name "customer /admin blocked" -Expected @(302) -Response $customerAdmin
        Assert-Location -Name "customer /admin denied location" -Expected "/access-denied" -Response $customerAdmin

        $logoutPage = Get-FormAndToken -Session $customer -Path "/logout"
        $logoutForm = New-Form -Values @{ __RequestVerificationToken = $logoutPage.Token }
        $loggedOut = Invoke-WebOnce -Session $customer -Path "/auth/logout" -Method POST -Form $logoutForm
        Assert-Status -Name "POST /auth/logout" -Expected @(302) -Response $loggedOut
        Assert-Location -Name "logout redirect" -Expected "/login?signedOut=true" -Response $loggedOut

        $afterLogout = Invoke-WebOnce -Session $customer -Path "/account"
        Assert-Status -Name "account after logout blocked" -Expected @(302) -Response $afterLogout
        Assert-Location -Name "account after logout location" -Expected "/login?returnUrl=" -Response $afterLogout
    }
    catch {
        Assert-Check -Name "customer Web auth flow" -Condition $false -Detail $_.Exception.Message
    }
    finally {
        $customer.Client.Dispose()
        $customer.Handler.Dispose()
    }

    $returning = New-WebSession
    try {
        $signedIn = Submit-SignIn -Session $returning -Email $CustomerEmail -Password $CustomerPassword
        Assert-Status -Name "POST /auth/login customer" -Expected @(302) -Response $signedIn
        Assert-Location -Name "customer login redirect" -Expected "/account" -Response $signedIn

        $restored = Invoke-WebOnce -Session $returning -Path "/account"
        Assert-Status -Name "customer session restored" -Expected @(200) -Response $restored
        Assert-Check -Name "restored account identity" -Condition ($restored.Body -like "*$CustomerEmail*") -Detail "email=$CustomerEmail"
    }
    catch {
        Assert-Check -Name "customer login flow" -Condition $false -Detail $_.Exception.Message
    }
    finally {
        $returning.Client.Dispose()
        $returning.Handler.Dispose()
    }

    if ([string]::IsNullOrWhiteSpace($AdminPassword)) {
        Write-Host "SKIP admin Web auth flow (set -AdminPassword or RABBENT_WEB_ADMIN_PASSWORD)"
    }
    else {
        $admin = New-WebSession
        try {
            $adminLogin = Submit-SignIn -Session $admin -Email $AdminEmail -Password $AdminPassword -ReturnUrl "/admin"
            Assert-Status -Name "POST /auth/login admin" -Expected @(302) -Response $adminLogin
            Assert-Location -Name "admin login redirect" -Expected "/admin" -Response $adminLogin

            foreach ($path in @("/admin", "/admin/products", "/admin/orders")) {
                $response = Invoke-WebOnce -Session $admin -Path $path
                Assert-Status -Name "admin $path" -Expected @(200) -Response $response
            }
        }
        catch {
            Assert-Check -Name "admin Web auth flow" -Condition $false -Detail $_.Exception.Message
        }
        finally {
            $admin.Client.Dispose()
            $admin.Handler.Dispose()
        }
    }
}

if ($script:failed) {
    Write-Host "WEB_SMOKE_FAIL"
    exit 1
}

Write-Host "WEB_SMOKE_PASS"
