using System.Security;

namespace LinhKienPCGiaSi.WindowsInstaller.Core.Services;

/// <summary>
/// Generates a clean, customizable Windows Unattend (OOBE bypass) XML file for W:\Windows\Panther\unattend.xml.
/// </summary>
public static class UnattendXmlBuilder
{
    public static string Build(string? username, bool autoLogonOnce = true)
    {
        var safeName = string.IsNullOrWhiteSpace(username) ? "User" : username.Trim();
        var xmlName = SecurityElement.Escape(safeName);
        var psName = safeName.Replace("'", "''");

        var autoLogonBlock = autoLogonOnce
            ? $"""
                  <AutoLogon>
                    <Password>
                      <Value></Value>
                      <PlainText>true</PlainText>
                    </Password>
                    <Enabled>true</Enabled>
                    <LogonCount>1</LogonCount>
                    <Username>{xmlName}</Username>
                  </AutoLogon>
            """
            : string.Empty;

        return $"""
            <?xml version="1.0" encoding="utf-8"?>
            <unattend xmlns="urn:schemas-microsoft-com:unattend">
              <settings pass="specialize">
                <component name="Microsoft-Windows-Shell-Setup" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS" xmlns:wcm="http://schemas.microsoft.com/WMIConfig/2002/State" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
                  <TimeZone>SE Asia Standard Time</TimeZone>
                </component>
                <component name="Microsoft-Windows-Deployment" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS" xmlns:wcm="http://schemas.microsoft.com/WMIConfig/2002/State" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
                  <RunSynchronous>
                    <RunSynchronousCommand wcm:action="add">
                      <Order>1</Order>
                      <Path>reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\OOBE" /v DisableZDP /t REG_DWORD /d 1 /f</Path>
                      <Description>Skip OOBE ZDP update check</Description>
                    </RunSynchronousCommand>
                    <RunSynchronousCommand wcm:action="add">
                      <Order>2</Order>
                      <Path>reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\OOBE" /v BypassNRO /t REG_DWORD /d 1 /f</Path>
                      <Description>Bypass OOBE online requirement</Description>
                    </RunSynchronousCommand>
                    <RunSynchronousCommand wcm:action="add">
                      <Order>3</Order>
                      <Path>reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate" /v DoNotConnectToWindowsUpdateInternetLocations /t REG_DWORD /d 1 /f</Path>
                      <Description>Temporarily block OOBE Windows Update internet check (restored on first logon)</Description>
                    </RunSynchronousCommand>
                    <RunSynchronousCommand wcm:action="add">
                      <Order>4</Order>
                      <Path>reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\CloudContent" /v DisableCloudOptimizedContent /t REG_DWORD /d 1 /f</Path>
                      <Description>Block OOBE cloud feature update content</Description>
                    </RunSynchronousCommand>
                    <RunSynchronousCommand wcm:action="add">
                      <Order>5</Order>
                      <Path>reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System" /v EnableFirstLogonAnimation /t REG_DWORD /d 0 /f</Path>
                      <Description>Skip First Sign-In Animation so Desktop loads immediately</Description>
                    </RunSynchronousCommand>
                  </RunSynchronous>
                </component>
              </settings>
              <settings pass="oobeSystem">
                <component name="Microsoft-Windows-International-Core" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS" xmlns:wcm="http://schemas.microsoft.com/WMIConfig/2002/State" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
                  <InputLocale>en-US</InputLocale>
                  <SystemLocale>en-US</SystemLocale>
                  <UILanguage>en-US</UILanguage>
                  <UserLocale>en-US</UserLocale>
                </component>
                <component name="Microsoft-Windows-Shell-Setup" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS" xmlns:wcm="http://schemas.microsoft.com/WMIConfig/2002/State" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
                  <OOBE>
                    <HideEULAPage>true</HideEULAPage>
                    <HideOEMRegistrationScreen>true</HideOEMRegistrationScreen>
                    <HideOnlineAccountScreens>true</HideOnlineAccountScreens>
                    <HideWirelessSetupInOOBE>true</HideWirelessSetupInOOBE>
                    <ProtectYourPC>3</ProtectYourPC>
                    <NetworkLocation>Work</NetworkLocation>
                  </OOBE>
            {autoLogonBlock}
                  <UserAccounts>
                    <LocalAccounts>
                      <LocalAccount wcm:action="add">
                        <Name>{xmlName}</Name>
                        <DisplayName>{xmlName}</DisplayName>
                        <Group>Administrators</Group>
                        <Password>
                          <Value></Value>
                          <PlainText>true</PlainText>
                        </Password>
                      </LocalAccount>
                    </LocalAccounts>
                  </UserAccounts>
                  <TimeZone>SE Asia Standard Time</TimeZone>
                  <FirstLogonCommands>
                    <SynchronousCommand wcm:action="add">
                      <Order>1</Order>
                      <RequiresUserInput>false</RequiresUserInput>
                      <CommandLine>REG ADD "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\ReserveManager" /t REG_DWORD /v ShippedWithReserves /d 0 /f</CommandLine>
                    </SynchronousCommand>
                    <SynchronousCommand wcm:action="add">
                      <Order>2</Order>
                      <RequiresUserInput>false</RequiresUserInput>
                      <CommandLine>DISM.exe /Online /Set-ReservedStorageState /State:Disabled</CommandLine>
                    </SynchronousCommand>
                    <SynchronousCommand wcm:action="add">
                      <Order>3</Order>
                      <RequiresUserInput>false</RequiresUserInput>
                      <CommandLine>powercfg -h on</CommandLine>
                    </SynchronousCommand>
                    <SynchronousCommand wcm:action="add">
                      <Order>4</Order>
                      <RequiresUserInput>false</RequiresUserInput>
                      <CommandLine>PowerShell Set-WinHomeLocation -GeoID 244</CommandLine>
                    </SynchronousCommand>
                    <SynchronousCommand wcm:action="add">
                      <Order>5</Order>
                      <RequiresUserInput>false</RequiresUserInput>
                      <CommandLine>tzutil /s "SE Asia Standard Time"</CommandLine>
                    </SynchronousCommand>
                    <SynchronousCommand wcm:action="add">
                      <Order>6</Order>
                      <RequiresUserInput>false</RequiresUserInput>
                      <CommandLine>REG ADD "HKCU\Control Panel\International" /v sShortDate /t REG_SZ /d "dd/MM/yyyy" /f</CommandLine>
                    </SynchronousCommand>
                    <SynchronousCommand wcm:action="add">
                      <Order>7</Order>
                      <RequiresUserInput>false</RequiresUserInput>
                      <CommandLine>PowerShell -NoProfile -Command "Set-LocalUser -Name '{psName}' -PasswordNeverExpires $true"</CommandLine>
                    </SynchronousCommand>
                    <SynchronousCommand wcm:action="add">
                      <Order>8</Order>
                      <RequiresUserInput>false</RequiresUserInput>
                      <CommandLine>reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate" /v DoNotConnectToWindowsUpdateInternetLocations /f</CommandLine>
                    </SynchronousCommand>
                  </FirstLogonCommands>
                </component>
              </settings>
            </unattend>
            """;
    }
}
