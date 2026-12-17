param(
  [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path,
  [string]$ApiUrl = 'http://localhost:5151',
  [string]$SqlServer = '.\SQLEXPRESS',
  [string]$AdminPassword = 'Admin@12345!Strong',
  [int]$TimeoutSec = 150
)
$ErrorActionPreference='Stop'
function Assert($cond,$msg){ if(-not $cond){ throw "ASSERT: $msg" } }
function Call($method,$path,$body=$null,$token=$null,$expect=200){
  $headers=@{Accept='application/json'}
  if($token){ $headers.Authorization = "Bearer $token" }
  $uri = "$ApiUrl$path"
  try {
    if($null -ne $body){
      $json = $body | ConvertTo-Json -Depth 10
      $res = Invoke-WebRequest -Uri $uri -Method $method -Headers $headers -ContentType 'application/json' -Body $json -UseBasicParsing -TimeoutSec 30
    } else {
      $res = Invoke-WebRequest -Uri $uri -Method $method -Headers $headers -UseBasicParsing -TimeoutSec 30
    }
  } catch [System.Net.WebException] {
    $r = $_.Exception.Response
    if($null -eq $r){ throw }
    $sr = New-Object IO.StreamReader($r.GetResponseStream()); $txt=$sr.ReadToEnd(); $sr.Close()
    $res = [pscustomobject]@{ StatusCode=[int]$r.StatusCode; Content=$txt }
  }
  $status=[int]$res.StatusCode
  $content=$res.Content
  $obj=$null; try { if($content){ $obj=$content | ConvertFrom-Json } } catch {}
  if($expect -is [array]){ Assert ($expect -contains $status) "$method $path expected $($expect -join ',') got $status :: $content" }
  else { Assert ($status -eq $expect) "$method $path expected $expect got $status :: $content" }
  return [pscustomobject]@{Status=$status; Body=$obj; Raw=$content}
}

$dbName = "Rabbent_FinalAcceptance_$([Guid]::NewGuid().ToString('N').Substring(0,8))"
$conn = "Server=$SqlServer;Database=$dbName;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=15"
$adminEmail = 'admin@rabbent.com'
$logOut = Join-Path $env:TEMP "rabbent-api-$dbName.out.log"
$logErr = Join-Path $env:TEMP "rabbent-api-$dbName.err.log"
$env:ConnectionStrings__DefaultConnection=$conn
$env:Jwt__Key='Rabbent_FinalAcceptance_Jwt_Key_2026_AtLeast32Chars!'
$env:AdminSeed__Password=$AdminPassword
$env:AdminSeed__Email=$adminEmail
$env:ASPNETCORE_URLS=$ApiUrl
$env:ASPNETCORE_ENVIRONMENT='Development'
$proc = Start-Process -FilePath 'dotnet' -ArgumentList @('run','--project','Rabbent.Api.csproj','--no-launch-profile') -WorkingDirectory $Root -PassThru -RedirectStandardOutput $logOut -RedirectStandardError $logErr
try {
  $up=$false
  for($i=0;$i -lt $TimeoutSec;$i++){
    try { $h=Call GET '/api/health' $null $null @(200,503); if($h.Status -eq 200){ $up=$true; break } } catch {}
    Start-Sleep -Seconds 1
  }
  if(-not $up){ throw "API did not become healthy. See $logOut / $logErr" }
  Write-Host "PASS health"

  $login = Call POST '/api/auth/login' @{email=$adminEmail; password=$AdminPassword}
  $adminToken=$login.Body.token; Assert $adminToken 'admin token missing'
  $me = Call GET '/api/auth/me' $null $adminToken 200
  Assert ($me.Body.role -eq 'Admin') 'admin role expected'
  Write-Host "PASS admin login"

  $rand = Get-Random -Maximum 999999
  $custEmail = "cust$rand@example.com"; $custPass='Cust@12345!Strong'
  $reg = Call POST '/api/auth/register' @{fullName='Test Customer'; email=$custEmail; password=$custPass; phone='03001234567'} $null 201
  $custToken=$reg.Body.token; Assert ($reg.Body.user.role -eq 'Customer') 'customer role'
  $badLogin = Call POST '/api/auth/login' @{email=$custEmail; password='wrong'} $null 401
  Write-Host "PASS customer register/login"

  $cats = Call GET '/api/categories'
  Assert ($cats.Body.Count -ge 1) 'categories seeded'
  $catId = $cats.Body[0].id
  $prods = Call GET '/api/products?page=1&pageSize=20&sortBy=price_desc'
  Assert ($prods.Body.items.Count -ge 1) 'products listed'
  $picked = $prods.Body.items | Where-Object { $_.effectivePrice -ge 1200 } | Select-Object -First 1
  if(-not $picked){ $picked = $prods.Body.items[0] }
  $prodId=$picked.id
  $pdetail = Call GET "/api/products/$prodId"
  $variantId = ($pdetail.Body.variants | Where-Object { $_.inStock -eq $true } | Select-Object -First 1).id
  Assert $variantId 'variant available'
  $avail = Call GET "/api/products/$prodId/availability"
  Assert ($avail.Body.inStock -eq $true) 'availability in stock'
  $search = Call GET "/api/products?search=$([uri]::EscapeDataString($pdetail.Body.name))&categoryId=$($pdetail.Body.categoryId)"
  Assert ($search.Body.totalCount -ge 1) 'search found'
  $active = Call GET '/api/coupons/active' $null $null 200
  Write-Host "PASS catalog"

  $prof = Call PUT '/api/auth/profile' @{fullName='Test Customer Updated'; phone='03009998877'} $custToken 200
  Assert ($prof.Body.fullName -eq 'Test Customer Updated') 'profile updated'
  $addr = Call POST '/api/addresses' @{label='Home'; fullName='Test Customer'; phone='03009998877'; addressLine1='12 Test St'; city='Karachi'; country='Pakistan'; isDefault=$true} $custToken 201
  $addrId=$addr.Body.id
  $addr2 = Call POST '/api/addresses' @{label='Office'; fullName='Test Customer'; phone='03009998877'; addressLine1='34 Office Rd'; city='Lahore'; country='Pakistan'; isDefault=$false} $custToken 201
  $setDef = Call PUT "/api/addresses/$($addr2.Body.id)/set-default" $null $custToken 200
  $addrs = Call GET '/api/addresses' $null $custToken 200
  Assert ($addrs.Body.Count -ge 2) 'addresses listed'
  $ship = Call GET '/api/delivery-locations' $null $custToken 200
  $shipId = ($ship.Body | Where-Object { $_.city -eq 'Karachi' } | Select-Object -First 1).id
  Assert $shipId 'Karachi delivery location'

  Call POST '/api/wishlist' @{productId=$prodId} $custToken 201 | Out-Null
  $wishList = Call GET '/api/wishlist' $null $custToken 200
  Assert ($wishList.Body.Count -ge 1) 'wishlist has item'
  Call DELETE "/api/wishlist/product/$prodId" $null $custToken 204 | Out-Null
  Write-Host "PASS profile/address/wishlist"

  $cartAdd = Call POST '/api/cart/items' @{productVariantId=$variantId; quantity=2} $custToken 200
  $cartItemId=$cartAdd.Body.items[0].id
  Call PUT "/api/cart/items/$cartItemId" @{quantity=1} $custToken 200 | Out-Null
  $cartGet = Call GET "/api/cart?deliveryLocationId=$shipId" $null $custToken 200
  Assert ($cartGet.Body.totalItems -ge 1) 'cart has items'
  $coupon = Call POST '/api/coupons/validate' @{code='WELCOME10'; orderAmount=[decimal]$cartGet.Body.subtotal} $custToken 200
  Assert ($coupon.Body.isValid -eq $true) 'coupon valid'
  Write-Host "PASS cart/coupon"

  $checkout = Call POST '/api/orders/checkout' @{addressId=$addrId; deliveryLocationId=$shipId; couponCode='WELCOME10'; paymentMethod='COD'; notes='acceptance test'} $custToken 201
  $orderId=$checkout.Body.id; Assert $orderId 'order created'
  $order = Call GET "/api/orders/$orderId" $null $custToken 200
  Assert ($order.Body.paymentMethod -eq 'COD') 'cod payment'
  $my = Call GET '/api/orders' $null $custToken 200
  Assert ($my.Body.totalCount -ge 1) 'my orders'
  Call POST '/api/orders/checkout' @{addressId=$addrId; deliveryLocationId=$shipId; paymentMethod='COD'} $custToken 400 | Out-Null
  Call POST '/api/cart/items' @{productVariantId=$variantId; quantity=1} $custToken 200 | Out-Null
  $o2 = Call POST '/api/orders/checkout' @{addressId=$addrId; deliveryLocationId=$shipId; paymentMethod='COD'} $custToken 201
  $cancel = Call POST "/api/orders/$($o2.Body.id)/cancel" @{reason='changed mind'} $custToken 200
  Assert ($cancel.Body.status -eq 'Cancelled') 'cancelled'
  Write-Host "PASS checkout/cancel"

  Call POST '/api/reviews' @{productId=$prodId; rating=5; comment='Great product'} $custToken 201 | Out-Null
  $myr = Call GET '/api/reviews/my' $null $custToken 200
  Assert ($myr.Body.totalCount -ge 1) 'my review'
  Write-Host "PASS review create"

  $rand2=Get-Random -Maximum 999999
  $cust2 = Call POST '/api/auth/register' @{fullName='Other Customer'; email="cust$rand2@example.com"; password='Cust@12345!Strong'; phone='03001112233'} $null 201
  $cust2Token=$cust2.Body.token
  Call GET "/api/orders/$orderId" $null $cust2Token 403 | Out-Null
  Call GET '/api/admin/dashboard' $null $custToken 403 | Out-Null
  Call GET '/api/cart' $null $null 401 | Out-Null
  Write-Host "PASS authz"

  $dash = Call GET '/api/admin/dashboard' $null $adminToken 200
  Assert ($dash.Body.totalProducts -ge 1) 'dashboard'
  $newCat = Call POST '/api/categories' @{name="TestCat$rand"; description='d'; isActive=$true} $adminToken 201
  Call PUT "/api/categories/$($newCat.Body.id)" @{name="TestCat$rand"; description='d2'; isActive=$true} $adminToken 200 | Out-Null
  $newProd = Call POST '/api/products' @{name="TestProd$rand"; description='d'; categoryId=$newCat.Body.id; brand='RB'; price=1000; discountPrice=900; imageUrl='https://example.com/p.jpg'; isActive=$true; variants=@(@{size='M'; color='Black'; sku="SKU$rand"; stockQuantity=10; lowStockThreshold=2; isActive=$true})} $adminToken 201
  $newProdId=$newProd.Body.id; $newVarId=$newProd.Body.variants[0].id
  Call PUT "/api/products/$newProdId" @{name="TestProd${rand}U"; description='d'; categoryId=$newCat.Body.id; brand='RB'; price=1100; discountPrice=900; imageUrl='https://example.com/p.jpg'; isActive=$true} $adminToken 200 | Out-Null
  $createdVar = Call POST "/api/products/$newProdId/variants" @{size='L'; color='White'; sku="SKU${rand}L"; stockQuantity=5; lowStockThreshold=1; isActive=$true} $adminToken 201
  $updVarId=$createdVar.Body.id
  Call PUT "/api/variants/$updVarId" @{size='L'; color='White'; sku="SKU${rand}L"; stockQuantity=8; lowStockThreshold=2; isActive=$true} $adminToken 200 | Out-Null
  Call PUT "/api/inventory/variant/$updVarId" @{quantity=12; lowStockThreshold=2} $adminToken 200 | Out-Null
  Call POST "/api/inventory/variant/$updVarId/adjust" @{adjustment=-1} $adminToken 200 | Out-Null
  $inv = Call GET "/api/inventory/variant/$updVarId" $null $adminToken 200
  Assert ($inv.Body.quantity -eq 11) 'inventory adjusted'
  $banner = Call POST '/api/banners' @{title="Banner$rand"; imageUrl='https://example.com/b.jpg'; linkUrl='/shop'; displayOrder=9; isActive=$true} $adminToken 201
  Call PUT "/api/banners/$($banner.Body.id)" @{title="Banner${rand}U"; imageUrl='https://example.com/b.jpg'; linkUrl='/shop'; displayOrder=9; isActive=$true} $adminToken 200 | Out-Null
  $loc = Call POST '/api/delivery-locations' @{name="Test Area$rand"; city="TestCity$rand"; deliveryFee=123; estimatedDeliveryDays=2; isActive=$true} $adminToken 201
  Call PUT "/api/delivery-locations/$($loc.Body.id)" @{name="Test Area$rand"; city="TestCity$rand"; deliveryFee=150; estimatedDeliveryDays=3; isActive=$true} $adminToken 200 | Out-Null
  $cp = Call POST '/api/coupons' @{code="SAVE$rand"; description='test'; discountType='Percentage'; discountValue=10; minOrderAmount=0; startsAt=(Get-Date).ToUniversalTime().AddDays(-1).ToString('o'); expiresAt=(Get-Date).ToUniversalTime().AddDays(10).ToString('o'); isActive=$true} $adminToken 201
  Call PUT "/api/coupons/$($cp.Body.id)" @{code="SAVE$rand"; description='test2'; discountType='Percentage'; discountValue=15; minOrderAmount=0; startsAt=(Get-Date).ToUniversalTime().AddDays(-1).ToString('o'); expiresAt=(Get-Date).ToUniversalTime().AddDays(10).ToString('o'); isActive=$true} $adminToken 200 | Out-Null
  $pending = Call GET '/api/reviews/admin/all?isApproved=false' $null $adminToken 200
  $revId = $pending.Body.items[0].id
  Call PUT "/api/reviews/admin/$revId/moderate" @{isApproved=$true} $adminToken 200 | Out-Null
  $newUser = Call POST '/api/users' @{fullName='Managed User'; email="managed$rand@example.com"; password='Cust@12345!Strong'; phone='03000000000'; role='Customer'} $adminToken 201
  Call PUT "/api/users/$($newUser.Body.id)" @{fullName='Managed User2'; email="managed$rand@example.com"; phone='03000000001'; role='Customer'; isActive=$true} $adminToken 200 | Out-Null
  $adminAddr = Call POST '/api/addresses/admin' @{userId=$newUser.Body.id; label='Home'; fullName='Managed User2'; phone='03000000001'; addressLine1='Addr1'; city='Karachi'; country='Pakistan'; isDefault=$true} $adminToken 201
  Call PUT "/api/addresses/admin/$($adminAddr.Body.id)" @{userId=$newUser.Body.id; label='Home'; fullName='Managed User2'; phone='03000000001'; addressLine1='Addr2'; city='Karachi'; country='Pakistan'; isDefault=$true} $adminToken 200 | Out-Null
  $adminOrders = Call GET '/api/orders/admin/all' $null $adminToken 200
  Assert ($adminOrders.Body.totalCount -ge 1) 'admin orders'
  Call PUT "/api/orders/admin/$($o2.Body.id)/status" @{status='Cancelled'} $adminToken 200 | Out-Null
  Call DELETE "/api/orders/admin/$($o2.Body.id)" $null $adminToken 204 | Out-Null
  Call DELETE "/api/addresses/admin/$($adminAddr.Body.id)" $null $adminToken 204 | Out-Null
  Call DELETE "/api/users/$($newUser.Body.id)" $null $adminToken 204 | Out-Null
  Call DELETE "/api/coupons/$($cp.Body.id)" $null $adminToken 204 | Out-Null
  Call DELETE "/api/delivery-locations/$($loc.Body.id)" $null $adminToken 204 | Out-Null
  Call DELETE "/api/banners/$($banner.Body.id)" $null $adminToken 204 | Out-Null
  Call DELETE "/api/reviews/admin/$revId" $null $adminToken 204 | Out-Null
  Call DELETE "/api/variants/$updVarId" $null $adminToken 204 | Out-Null
  $vars2 = Call GET "/api/products/$newProdId/variants" $null $adminToken 200
  foreach($v in $vars2.Body){ Call DELETE "/api/variants/$($v.id)" $null $adminToken 204 | Out-Null }
  Call DELETE "/api/products/$newProdId" $null $adminToken 204 | Out-Null
  Call DELETE "/api/categories/$($newCat.Body.id)" $null $adminToken 204 | Out-Null
  Write-Host "PASS admin CRUD"

  Write-Host "ALL_API_ACCEPTANCE_PASS"
  Write-Host "DB=$dbName"
  exit 0
}
finally {
  if($proc -and -not $proc.HasExited){ Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
  Start-Sleep -Seconds 1
  $drop = "IF DB_ID('$dbName') IS NOT NULL BEGIN ALTER DATABASE [$dbName] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$dbName]; END"
  try { sqlcmd -S $SqlServer -E -C -Q $drop | Out-Null; Write-Host "DROPPED_DB=$dbName" } catch { Write-Host "WARN: could not drop db" }
}









