#requires -Version 5.1
# Chỉ dùng tệp giả, mã giả và thư mục kiểm thử riêng của phiên.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Scratch)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\Core.ps1"
function Check($ok,$label){if(!$ok){throw "FAIL: $label"};"OK: $label"}
Check (Test-Path -LiteralPath "$PSScriptRoot\WatchLib.ps1") 'Đã có thư viện theo dõi'
. "$PSScriptRoot\WatchLib.ps1"
$work=[IO.Path]::Combine($Scratch,('watch-test-'+[guid]::NewGuid().ToString('N')))
[void][IO.Directory]::CreateDirectory($work); Assert-MemoryLocalPath $work
$path=Join-Path $work 'transcript.jsonl'
$fakeUser=@{source='USER_EXPLICIT';status='DONE';type='USER_INPUT';content='<USER_REQUEST>Vẽ khung A3</USER_REQUEST>'}
$fakeReply=@{source='MODEL';status='DONE';type='PLANNER_RESPONSE';content='Đã xử lý khung A3.'}
$fakeTool=@{source='MODEL';status='DONE';type='PLANNER_RESPONSE';content='bản nháp';tool_calls=@(@{name='test'})}
$privateReply=@{source='MODEL';status='DONE';type='PLANNER_RESPONSE';content='password: FAKE_VALUE'}
function Set-Fixture($target,$items){[IO.File]::WriteAllLines($target,[string[]]@($items|ForEach-Object {$_|ConvertTo-Json -Depth 5 -Compress}),[Text.Encoding]::UTF8)}
$eventName='Local\AGY-Test-'+[guid]::NewGuid().ToString('N')
$lease=New-WatchLease $eventName
$fs=$null
try {
    $dup=$false;try{$second=New-WatchLease $eventName;$second.Dispose()}catch{$dup=$_.Exception.Message -ceq 'Watch:AlreadyRunning'}
    Check $dup 'Không cho chạy trùng'
    Check (Test-WatchActive $eventName) 'Phát hiện đúng bộ theo dõi đang hoạt động'
    $fs=[AGYWatch.Changes]::new($work,$work)
    Set-Fixture "$work\unrelated.jsonl" @($fakeUser)
    Check ($fs.Next($lease,180) -eq 'Timeout') 'Không nhận tệp khác'
    Set-Fixture $path @($fakeUser,$fakeTool)
    Check ($fs.Next($lease,3000) -eq 'Changed') 'Nhận sự kiện tạo và ghi tệp'
    $filtered=Read-CheckedChat $work
    Check ((Get-WatchAction $filtered $false) -eq 'Pending') 'Bỏ qua lượt đang gọi công cụ'
    Set-Fixture "$work\new.txt" @($fakeUser,$fakeReply)
    [IO.File]::Replace("$work\new.txt",$path,[NullString]::Value)
    Check ($fs.Next($lease,3000) -eq 'Changed') 'Nhận thay thế nguyên tử'
    $filtered=Read-CheckedChat $work
    Check ((Get-WatchAction $filtered $false) -eq 'Complete') 'Nhận đúng đáp cuối'
    $pc='PC-100000000001';$cid=[guid]::NewGuid().ToString();$pidFake=[guid]::NewGuid().ToString()
    $first=Save-ChatSnapshot $work 'Autocad_2026_API' $pc $cid $filtered.Text
    Publish-Receipt $first.Path $pc $cid $pidFake $filtered.Text
    Check ($first.Changed -and [IO.File]::Exists($first.Path+'.agy3')) 'Ghi bản lọc giả và dấu đối chiếu'
    Set-Fixture $path @($fakeUser,$fakeReply)
    Check ($fs.Next($lease,3000) -eq 'Changed') 'Nhận thay đổi tiếp theo'
    $again=Save-ChatSnapshot $work 'Autocad_2026_API' $pc $cid (Read-CheckedChat $work).Text
    Check (!$again.Changed -and $again.Path -ceq $first.Path) 'Không thêm phiên bản trùng'
    Set-Fixture $path @($fakeUser,$fakeReply,$fakeUser,$fakeTool)
    $active=Read-CheckedChat $work
    Check ((Get-WatchAction $active $true) -eq 'Previous' -and (Read-CheckedChat $work -PriorOnly).Text -ceq $filtered.Text) 'Lần đầu chỉ lấy lịch sử trước lượt đang soạn'
    Set-Fixture $path @($fakeUser,$privateReply)
    Check ((Get-WatchAction (Read-CheckedChat $work) $false) -eq 'Filtered') 'Không coi đáp bị lọc là bản hoàn chỉnh'
    [IO.File]::WriteAllText($path,'{')
    Check ((Get-WatchAction (Read-CheckedChat $work) $false) -eq 'Retry') 'Không lưu JSON dở'
    $s=New-WatchResult 'Saved' 'Change' ([pscustomobject]@{File='v00000001.txt';Messages=2;Filtered=0;ReplyKept=$true;Text='NEVER_OUTPUT'})
    Write-WatchStatus $work $s
    Write-WatchStatus $work (New-WatchResult 'Pending' 'Change' $null) $s
    $report=[IO.File]::ReadAllText("$work\LastWatch.json")
    Check (!$report.Contains('NEVER_OUTPUT') -and ($report|ConvertFrom-Json).LastSaved.File -eq 'v00000001.txt') 'Báo cáo không chứa nội dung và giữ lần thành công gần nhất'
    $fs.Dispose();$fs=[AGYWatch.Changes]::new($work,$work)
    [IO.File]::WriteAllText("$work\PAUSE",'')
    Check ($fs.Next($lease,3000) -eq 'Stop') 'Dừng khi nhận PAUSE'
    $fs.Dispose();$fs=[AGYWatch.Changes]::new($work,$work)
    Request-WatchStop $eventName
    Check ($fs.Next($lease,3000) -eq 'Stop') 'Dừng bằng lệnh tại máy'
}finally{if($fs){$fs.Dispose()};$lease.Dispose()}
Check (!(Test-WatchActive $eventName)) 'Đã giải phóng khóa phiên'
# Kiểm tra sai phạm vi mà không mở dữ liệu, không thay đổi biến môi trường hoặc gọi API.
$unrelated=[pscustomobject]@{Device='PC-100000000009';Box='C:\Unit';Scope=@{ProjectId=[guid]::NewGuid().ToString();Workspace='C:\Unit\Autocad 2026_API'}}
$denied=$false
try{Assert-WatchBinding $unrelated ([guid]::NewGuid().ToString())}catch{$denied=$_.Exception.Message -ceq 'Watch:ContextChanged'}
Check $denied 'Từ chối cấu hình không đúng trước khi đọc'
