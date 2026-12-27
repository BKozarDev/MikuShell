param([string]$kind='plain')
[void][Windows.UI.Notifications.ToastNotificationManager,Windows.UI.Notifications,ContentType=WindowsRuntime]; [void][Windows.Data.Xml.Dom.XmlDocument,Windows.Data.Xml.Dom,ContentType=WindowsRuntime]
$id='{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe'
$h=[Windows.UI.Notifications.ToastNotificationManager]::History; if($kind -eq 'clear'){$h.RemoveGroup('macshelltest',$id);exit}
$n=if($kind -match '^\d+$'){[int]$kind}else{1}
for($i=1;$i -le $n;$i++){$name=if($i -eq 1){'Проверка MacShell'}else{"Проверка MacShell $i"}
$act=if($kind -eq 'full'){"<actions><input id='r' type='text' placeHolderContent='Ответ'/><action content='Отправить' activationType='system' arguments='dismiss' hint-inputId='r'/><action content='Понятно' activationType='system' arguments='dismiss'/><action content='Позже' activationType='system' arguments='snooze'/></actions>"}else{''}
$x=New-Object Windows.Data.Xml.Dom.XmlDocument; $x.LoadXml("<toast ><visual><binding template='ToastGeneric'><text>$name</text><text>Короткий текст для проверки уведомлений</text></binding></visual>$act<audio silent='true'/></toast>")
$t=New-Object Windows.UI.Notifications.ToastNotification $x; $t.Tag="t$i"; $t.Group='macshelltest'; $t.ExpirationTime=[DateTimeOffset]::Now.AddMinutes(5); [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier($id).Show($t)}
