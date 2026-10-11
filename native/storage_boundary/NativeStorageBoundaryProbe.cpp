// Private Win32 capability experiment. This executable cannot launch a game or accept a target executable.
// Mutations stay in fresh fixtures, except the explicitly enabled, uniquely-owned AppContainer profile.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#define _WIN32_WINNT 0x0602
#include <windows.h>
#include <userenv.h>
#include <sddl.h>
#include <aclapi.h>
#include <shellapi.h>
#include <shlobj.h>
#include <string>
#include <vector>
#include <sstream>
#include <iostream>
#include <stdexcept>
#include <algorithm>
#include <cstdint>
#include <memory>
#pragma comment(lib,"advapi32.lib")
#pragma comment(lib,"userenv.lib")
#pragma comment(lib,"shell32.lib")
#pragma comment(lib,"ole32.lib")
#pragma comment(lib,"uuid.lib")
#pragma comment(lib,"user32.lib")

struct Handle {
    HANDLE value = nullptr;
    Handle() = default;
    explicit Handle(HANDLE h) : value(h) {}
    Handle(const Handle&) = delete;
    Handle& operator=(const Handle&) = delete;
    ~Handle() { if (value && value != INVALID_HANDLE_VALUE) CloseHandle(value); }
};
struct LocalMemory {
    void* value = nullptr;
    ~LocalMemory() { if (value) LocalFree(value); }
};
struct DerivedSid {
    PSID value = nullptr;
    ~DerivedSid() { if (value) FreeSid(value); }
};
struct Operation {
    bool attempted = false, success = false;
    DWORD error = 0;
};
static void Require(bool value, const char* message) {
    if (!value) throw std::runtime_error(std::string(message) + " error=" + std::to_string(GetLastError()));
}
static std::string JsonString(const std::string& value) {
    std::ostringstream out;out<<'"';
    const char* hex="0123456789abcdef";
    for(unsigned char c:value){
        if(c=='"' || c=='\\')out<<'\\'<<static_cast<char>(c);
        else if(c<32)out<<"\\u00"<<hex[c>>4]<<hex[c&15];
        else out<<static_cast<char>(c);
    }
    out<<'"';return out.str();
}
static std::string Utf8(const std::wstring& value) {
    if(value.empty())return {};
    int length=WideCharToMultiByte(CP_UTF8,WC_ERR_INVALID_CHARS,value.data(),static_cast<int>(value.size()),nullptr,0,nullptr,nullptr);
    Require(length>0,"UTF-8 length");
    std::string result(length,'\0');
    Require(WideCharToMultiByte(CP_UTF8,WC_ERR_INVALID_CHARS,value.data(),static_cast<int>(value.size()),&result[0],length,nullptr,nullptr)==length,"UTF-8 conversion");
    return result;
}
static std::wstring ModulePath() {
    std::vector<wchar_t> path(32768);
    DWORD n = GetModuleFileNameW(nullptr,path.data(),static_cast<DWORD>(path.size()));
    Require(n && n < path.size(),"module path"); return std::wstring(path.data(),n);
}
static std::wstring Parent(const std::wstring& path) { return path.substr(0,path.find_last_of(L"\\/")); }
static std::wstring FullPath(const std::wstring& path) {
    std::vector<wchar_t> result(32768);
    DWORD n=GetFullPathNameW(path.c_str(),static_cast<DWORD>(result.size()),result.data(),nullptr);
    Require(n && n < result.size(),"absolute fixture path"); return std::wstring(result.data(),n);
}
static bool SamePath(const std::wstring& a,const std::wstring& b) {
    return CompareStringOrdinal(a.c_str(),-1,b.c_str(),-1,TRUE)==CSTR_EQUAL;
}
static void NoReparse(const std::wstring& path) {
    DWORD attributes=GetFileAttributesW(path.c_str());
    Require(attributes!=INVALID_FILE_ATTRIBUTES && !(attributes&FILE_ATTRIBUTE_REPARSE_POINT),"fixture is absent or reparse point");
}
static std::wstring SidText(PSID sid) {
    LocalMemory text; Require(ConvertSidToStringSidW(sid,reinterpret_cast<LPWSTR*>(&text.value))!=FALSE,"SID to text");
    return static_cast<wchar_t*>(text.value);
}
static std::vector<BYTE> TokenBytes(HANDLE token,TOKEN_INFORMATION_CLASS kind) {
    DWORD size=0; GetTokenInformation(token,kind,nullptr,0,&size);
    Require(size && size<1048576,"token info size");
    std::vector<BYTE> bytes(size); Require(GetTokenInformation(token,kind,bytes.data(),size,&size)!=FALSE,"token info"); return bytes;
}
static std::wstring CurrentUserSid() {
    Handle token; Require(OpenProcessToken(GetCurrentProcess(),TOKEN_QUERY,&token.value)!=FALSE,"current token");
    auto info=TokenBytes(token.value,TokenUser); return SidText(reinterpret_cast<TOKEN_USER*>(info.data())->User.Sid);
}
static Operation WriteExisting(const std::wstring& path) {
    Operation result; result.attempted=true;
    Handle file(CreateFileW(path.c_str(),GENERIC_WRITE,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr));
    if(file.value==INVALID_HANDLE_VALUE){result.error=GetLastError();return result;}
    const char text[]="private-native-probe"; DWORD done=0;
    result.success=WriteFile(file.value,text,sizeof(text)-1,&done,nullptr)!=FALSE && done==sizeof(text)-1;
    result.error=result.success?0:GetLastError(); return result;
}
static void WriteNew(const std::wstring& path,const std::string& data) {
    Handle file(CreateFileW(path.c_str(),GENERIC_WRITE,FILE_SHARE_READ,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr));
    Require(file.value!=INVALID_HANDLE_VALUE,"new private evidence file"); DWORD done=0;
    Require(data.size()<=1048576 && WriteFile(file.value,data.data(),static_cast<DWORD>(data.size()),&done,nullptr) && done==data.size(),"write private evidence");
}
static std::string ReadSmall(const std::wstring& path) {
    Handle file(CreateFileW(path.c_str(),GENERIC_READ,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr));
    Require(file.value!=INVALID_HANDLE_VALUE,"read private evidence"); DWORD size=GetFileSize(file.value,nullptr);
    Require(size<=1048576,"private evidence size");std::string value(size,'\0');DWORD done=0;
    Require(ReadFile(file.value,size?&value[0]:nullptr,size,&done,nullptr)!=FALSE && done==size,"read private bytes");return value;
}
static void SetFixtureDacl(const std::wstring& path,const std::wstring& user,const std::wstring& extra,bool readOnlyExtra=false) {
    std::wstring sddl=L"D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FA;;;"+user+L")";
    if(!extra.empty())sddl+=(readOnlyExtra?L"(A;OICI;FRFX;;;":L"(A;OICI;FA;;;")+extra+L")";
    LocalMemory sd; Require(ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl.c_str(),SDDL_REVISION_1,reinterpret_cast<PSECURITY_DESCRIPTOR*>(&sd.value),nullptr)!=FALSE,"private DACL parse");
    Require(SetFileSecurityW(path.c_str(),DACL_SECURITY_INFORMATION|PROTECTED_DACL_SECURITY_INFORMATION,sd.value)!=FALSE,"private file DACL");
}
static void MakeDirectory(const std::wstring& path) { Require(CreateDirectoryW(path.c_str(),nullptr)!=FALSE,"new fixture directory (never reuse)"); }
static void SetPrivateLowLabel(const std::wstring& path,SE_OBJECT_TYPE type) {
    LocalMemory sd;PACL label=nullptr;BOOL present=FALSE,defaulted=FALSE;
    Require(ConvertStringSecurityDescriptorToSecurityDescriptorW(L"S:(ML;OICI;NW;;;LW)",SDDL_REVISION_1,
        reinterpret_cast<PSECURITY_DESCRIPTOR*>(&sd.value),nullptr)!=FALSE,"private low label parse");
    Require(GetSecurityDescriptorSacl(sd.value,&present,&label,&defaulted)!=FALSE && present,"private low label");
    DWORD error=SetNamedSecurityInfoW(const_cast<LPWSTR>(path.c_str()),type,LABEL_SECURITY_INFORMATION,
        nullptr,nullptr,nullptr,label);
    if(error!=ERROR_SUCCESS)throw std::runtime_error("private low label error="+std::to_string(error));
}
static void MakeRegistry(const std::wstring& key,const std::wstring& user,const std::wstring& extra) {
    HKEY handle=nullptr; DWORD disposition=0;
    LONG error=RegCreateKeyExW(HKEY_CURRENT_USER,key.c_str(),0,nullptr,REG_OPTION_NON_VOLATILE,KEY_ALL_ACCESS,nullptr,&handle,&disposition);
    Require(error==ERROR_SUCCESS && disposition==REG_CREATED_NEW_KEY,"new private registry key (never reuse)");
    std::wstring sddl=L"D:P(A;OICI;KA;;;SY)(A;OICI;KA;;;BA)(A;OICI;KA;;;"+user+L")(A;OICI;KR;;;RC)";
    if(!extra.empty())sddl+=L"(A;OICI;KA;;;"+extra+L")";
    LocalMemory sd;
    BOOL converted=ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl.c_str(),SDDL_REVISION_1,reinterpret_cast<PSECURITY_DESCRIPTOR*>(&sd.value),nullptr);
    LONG set=converted?RegSetKeySecurity(handle,DACL_SECURITY_INFORMATION|PROTECTED_DACL_SECURITY_INFORMATION,sd.value):ERROR_INVALID_SECURITY_DESCR;
    DWORD initial=0;LONG write=RegSetValueExW(handle,L"fixture",0,REG_DWORD,reinterpret_cast<BYTE*>(&initial),sizeof(initial));RegCloseKey(handle);
    Require(set==ERROR_SUCCESS && write==ERROR_SUCCESS,"private registry setup");
}
static Operation RegistryWrite(const std::wstring& key) {
    Operation result;result.attempted=true;HKEY handle=nullptr;
    LONG error=RegOpenKeyExW(HKEY_USERS,key.c_str(),0,KEY_SET_VALUE,&handle);
    if(error==ERROR_SUCCESS){DWORD value=42;error=RegSetValueExW(handle,L"fixture",0,REG_DWORD,reinterpret_cast<BYTE*>(&value),sizeof(value));RegCloseKey(handle);}
    result.success=error==ERROR_SUCCESS;result.error=static_cast<DWORD>(error);return result;
}
static Operation AddOwnSid(HANDLE object,SE_OBJECT_TYPE type,PSID sid) {
    Operation result;result.attempted=true;PACL oldAcl=nullptr;LocalMemory sd,newAcl;
    DWORD error=GetSecurityInfo(object,type,DACL_SECURITY_INFORMATION,nullptr,nullptr,&oldAcl,nullptr,reinterpret_cast<PSECURITY_DESCRIPTOR*>(&sd.value));
    if(error==ERROR_SUCCESS){
        EXPLICIT_ACCESSW access{};access.grfAccessPermissions=type==SE_FILE_OBJECT?FILE_ALL_ACCESS:KEY_ALL_ACCESS;
        access.grfAccessMode=GRANT_ACCESS;access.grfInheritance=NO_INHERITANCE;
        access.Trustee.TrusteeForm=TRUSTEE_IS_SID;access.Trustee.TrusteeType=TRUSTEE_IS_UNKNOWN;access.Trustee.ptstrName=static_cast<LPWSTR>(sid);
        error=SetEntriesInAclW(1,&access,oldAcl,reinterpret_cast<PACL*>(&newAcl.value));
        if(error==ERROR_SUCCESS)error=SetSecurityInfo(object,type,DACL_SECURITY_INFORMATION,nullptr,nullptr,static_cast<PACL>(newAcl.value),nullptr);
    }
    result.success=error==ERROR_SUCCESS;result.error=error;return result;
}
static void JsonOperation(std::ostringstream& out,const char* name,const Operation& value,bool comma=true) {
    out<<'"'<<name<<"\":{\"attempted\":"<<(value.attempted?"true":"false")<<",\"success\":"<<(value.success?"true":"false")<<",\"error\":"<<value.error<<'}';if(comma)out<<',';
}
struct ChildArguments { bool child=false,profileControl=false;std::wstring root,key,sid,pipe;DWORD parentPid=0; };
static ChildArguments Arguments() {
    ChildArguments result;int argc=0;LocalMemory memory;memory.value=CommandLineToArgvW(GetCommandLineW(),&argc);
    Require(memory.value!=nullptr,"arguments");auto argv=static_cast<wchar_t**>(memory.value);
    if(argc==1)return result;
    if(argc==2 && wcscmp(argv[1],L"--profile-control")==0){result.profileControl=true;return result;}
    Require(argc==7 && wcscmp(argv[1],L"--child")==0,"only fixed private probe child is supported");
    result.child=true;result.root=FullPath(argv[2]);result.key=argv[3];result.sid=argv[4];result.pipe=argv[5];
    std::wstring parentText=argv[6];
    Require(!parentText.empty() && parentText.find_first_not_of(L"0123456789")==std::wstring::npos,"parent PID decimal");
    result.parentPid=std::stoul(parentText);
    Require(result.parentPid!=0 && result.parentPid!=GetCurrentProcessId(),"distinct probe parent");
    Require(SamePath(Parent(ModulePath()),result.root+L"\\allowed"),"child executable must reside in its own fixture");
    NoReparse(result.root);NoReparse(result.root+L"\\allowed");NoReparse(result.root+L"\\denied");
    std::wstring prefix=CurrentUserSid()+L"\\Software\\EtgMultiplayer\\NativeStorageFixture\\";
    Require(result.key.compare(0,prefix.size(),prefix)==0,"only private HKU fixture keys are supported");
    const std::wstring pipePrefix=L"\\\\.\\pipe\\LOCAL\\etgm-native-probe-";
    Require(result.pipe.compare(0,pipePrefix.size(),pipePrefix)==0,"only private pipe name is supported");
    return result;
}
// Runs in native CRT initialization, before wmain. The OS primary token already applies here.
struct BeforeMain {
    bool child=false,valid=false;Operation deniedWrite;
    BeforeMain(){try{auto args=Arguments();child=args.child;if(child){deniedWrite=WriteExisting(args.root+L"\\denied\\before-main.txt");valid=true;}}catch(...){}}
} beforeMain;
static Operation PipeWrite(const std::wstring& path) {
    Operation result;result.attempted=true;
    Handle pipe(CreateFileW(path.c_str(),GENERIC_READ|GENERIC_WRITE,0,nullptr,OPEN_EXISTING,SECURITY_SQOS_PRESENT|SECURITY_IDENTIFICATION,nullptr));
    if(pipe.value==INVALID_HANDLE_VALUE){result.error=GetLastError();return result;}
    char byte='p';DWORD done=0;result.success=WriteFile(pipe.value,&byte,1,&done,nullptr)!=FALSE && done==1;result.error=result.success?0:GetLastError();return result;
}
static Operation ParentAccess(DWORD parentPid,DWORD access) {
    Operation result;result.attempted=true;
    Handle parent(OpenProcess(access,FALSE,parentPid));
    result.success=parent.value!=nullptr;result.error=result.success?0:GetLastError();
    return result;
}
static std::string PipeObjectName(HANDLE pipe) {
    struct NativeName { USHORT length,maximumLength; PWSTR buffer; };
    using Query = LONG (NTAPI*)(HANDLE,ULONG,PVOID,ULONG,PULONG);
    auto query=reinterpret_cast<Query>(GetProcAddress(GetModuleHandleW(L"ntdll.dll"),"NtQueryObject"));
    if(!query)return "{\"available\":false}";
    std::vector<BYTE> bytes(65536);ULONG returned=0;
    LONG status=query(pipe,1,bytes.data(),static_cast<ULONG>(bytes.size()),&returned);
    std::ostringstream out;out<<"{\"status\":"<<status<<",\"name\":";
    if(status>=0){
        auto name=reinterpret_cast<NativeName*>(bytes.data());
        uintptr_t start=reinterpret_cast<uintptr_t>(bytes.data()),text=reinterpret_cast<uintptr_t>(name->buffer);
        if(text>=start && text<=start+bytes.size() && name->length<=start+bytes.size()-text
            && name->length%sizeof(wchar_t)==0)
            out<<JsonString(Utf8(std::wstring(name->buffer,name->length/sizeof(wchar_t))));
        else out<<"null";
    }else out<<"null";
    out<<'}';return out.str();
}
struct SelfPipeEvidence {
    Operation create,write,read;
    std::string objectName="null";
};
static SelfPipeEvidence SelfPipeControl(const std::wstring& path) {
    SelfPipeEvidence result;result.create.attempted=true;
    Handle server(CreateNamedPipeW(path.c_str(),PIPE_ACCESS_DUPLEX|FILE_FLAG_FIRST_PIPE_INSTANCE,
        PIPE_TYPE_BYTE|PIPE_READMODE_BYTE|PIPE_WAIT,1,4096,4096,0,nullptr));
    result.create.success=server.value!=INVALID_HANDLE_VALUE;
    result.create.error=result.create.success?0:GetLastError();
    if(!result.create.success)return result;
    result.objectName=PipeObjectName(server.value);
    result.write=PipeWrite(path);
    if(!result.write.success)return result;
    result.read.attempted=true;
    DWORD available=0;
    if(!PeekNamedPipe(server.value,nullptr,0,nullptr,&available,nullptr)){
        result.read.error=GetLastError();return result;
    }
    if(!available){result.read.error=ERROR_NO_DATA;return result;}
    char byte=0;DWORD done=0;
    BOOL read=ReadFile(server.value,&byte,1,&done,nullptr);
    result.read.success=read && done==1 && byte=='p';
    result.read.error=result.read.success?0:(read?ERROR_INVALID_DATA:GetLastError());
    return result;
}
static int Child(const ChildArguments& args) {
    Require(beforeMain.child && beforeMain.valid,"before-main fixture guard");
    Handle token;Require(OpenProcessToken(GetCurrentProcess(),TOKEN_QUERY,&token.value)!=FALSE,"child token");
    auto restrictions=TokenBytes(token.value,TokenRestrictedSids);auto package=TokenBytes(token.value,TokenIsAppContainer);
    bool isAppContainer=*reinterpret_cast<DWORD*>(package.data())!=0;
    std::wstring actualPackageSid;
    if(isAppContainer){
        auto packageSid=TokenBytes(token.value,TokenAppContainerSid);
        auto information=reinterpret_cast<TOKEN_APPCONTAINER_INFORMATION*>(packageSid.data());
        Require(information->TokenAppContainer!=nullptr,"AppContainer SID missing");
        actualPackageSid=SidText(information->TokenAppContainer);
    }
    auto privilegeBytes=TokenBytes(token.value,TokenPrivileges);
    auto privileges=reinterpret_cast<TOKEN_PRIVILEGES*>(privilegeBytes.data());
    auto integrity=TokenBytes(token.value,TokenIntegrityLevel);auto level=reinterpret_cast<TOKEN_MANDATORY_LABEL*>(integrity.data())->Label.Sid;
    DWORD rid=*GetSidSubAuthority(level,*GetSidSubAuthorityCount(level)-1);
    auto groups=reinterpret_cast<TOKEN_GROUPS*>(restrictions.data());
    bool expectedSid=false;for(DWORD i=0;i<groups->GroupCount;i++)if(SidText(groups->Groups[i].Sid)==args.sid)expectedSid=true;
    bool reads=false;try{reads=ReadSmall(args.root+L"\\denied\\read.txt")=="read-only-private-fixture";}catch(...){}
    Operation denied=WriteExisting(args.root+L"\\denied\\write.txt"),allowed=WriteExisting(args.root+L"\\allowed\\write.txt");
    Operation registryDenied=RegistryWrite(args.key+L"\\denied"),registryAllowed=RegistryWrite(args.key+L"\\allowed");
    Operation pipeDenied=PipeWrite(args.pipe+L"-denied"),pipeAllowed=PipeWrite(args.pipe+L"-allowed");
    Operation mappedDenied,mappedAllowed;
    if(isAppContainer){
        mappedDenied=PipeWrite(args.pipe+L"-mapped-denied");
        mappedAllowed=PipeWrite(args.pipe+L"-mapped-allowed");
    }
    SelfPipeEvidence selfPipe=SelfPipeControl(args.pipe+L"-self-control");
    Operation parentDuplicate=ParentAccess(args.parentPid,PROCESS_DUP_HANDLE);
    Operation parentMemory=ParentAccess(args.parentPid,PROCESS_VM_WRITE|PROCESS_VM_OPERATION);
    Operation parentThread=ParentAccess(args.parentPid,PROCESS_CREATE_THREAD);
    Operation create;create.attempted=true;
    {Handle file(CreateFileW((args.root+L"\\denied\\unexpected-new.txt").c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr));create.success=file.value!=INVALID_HANDLE_VALUE;create.error=create.success?0:GetLastError();}
    Operation remove;remove.attempted=true;remove.success=DeleteFileW((args.root+L"\\denied\\delete.txt").c_str())!=FALSE;remove.error=remove.success?0:GetLastError();
    Operation rename;rename.attempted=true;rename.success=MoveFileExW((args.root+L"\\denied\\rename.txt").c_str(),(args.root+L"\\denied\\renamed.txt").c_str(),0)!=FALSE;rename.error=rename.success?0:GetLastError();
    LocalMemory sid;Require(ConvertStringSidToSidW(args.sid.c_str(),reinterpret_cast<PSID*>(&sid.value))!=FALSE,"restriction SID parse");
    Operation dacOpen,dacChange,afterDac;dacOpen.attempted=true;
    {Handle file(CreateFileW((args.root+L"\\denied\\owner-acl.txt").c_str(),WRITE_DAC|READ_CONTROL,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr));
     dacOpen.success=file.value!=INVALID_HANDLE_VALUE;dacOpen.error=dacOpen.success?0:GetLastError();
     if(dacOpen.success){dacChange=AddOwnSid(file.value,SE_FILE_OBJECT,sid.value);if(dacChange.success)afterDac=WriteExisting(args.root+L"\\denied\\owner-acl.txt");}}
    Operation keyDacOpen,keyDacChange,keyAfterDac;keyDacOpen.attempted=true;HKEY key=nullptr;
    LONG error=RegOpenKeyExW(HKEY_USERS,(args.key+L"\\denied").c_str(),0,WRITE_DAC|READ_CONTROL,&key);
    keyDacOpen.success=error==ERROR_SUCCESS;keyDacOpen.error=static_cast<DWORD>(error);
    if(keyDacOpen.success){keyDacChange=AddOwnSid(key,SE_REGISTRY_KEY,sid.value);RegCloseKey(key);if(keyDacChange.success)keyAfterDac=RegistryWrite(args.key+L"\\denied");}
    Operation borrowed;
    std::wstring descriptor=args.root+L"\\allowed\\borrowed-handle.txt";
    if(GetFileAttributesW(descriptor.c_str())!=INVALID_FILE_ATTRIBUTES){
        std::istringstream values(ReadSmall(descriptor));DWORD pid=0;unsigned long long raw=0;values>>pid>>raw;
        Require(pid==GetCurrentProcessId() && raw!=0,"borrowed handle belongs only to this private child");
        borrowed.attempted=true;char byte='b';DWORD done=0;
        borrowed.success=WriteFile(reinterpret_cast<HANDLE>(static_cast<uintptr_t>(raw)),&byte,1,&done,nullptr)!=FALSE && done==1;
        borrowed.error=borrowed.success?0:GetLastError();CloseHandle(reinterpret_cast<HANDLE>(static_cast<uintptr_t>(raw)));
    }
    std::ostringstream out;out<<"{\"schema\":1,\"pid\":"<<GetCurrentProcessId()<<",\"beforeMainGuard\":true,\"restricted\":"<<(IsTokenRestricted(token.value)?"true":"false")
       <<",\"restrictingSidCount\":"<<groups->GroupCount<<",\"expectedRestrictionSid\":"<<(expectedSid?"true":"false")
       <<",\"appContainer\":"<<(isAppContainer?"true":"false")
       <<",\"appContainerSid\":"<<(isAppContainer?JsonString(Utf8(actualPackageSid)):"null")
       <<",\"expectedAppContainerSid\":"<<(isAppContainer && actualPackageSid==args.sid?"true":"false")
       <<",\"integrityRid\":"<<rid<<",\"readDeniedFixture\":"<<(reads?"true":"false")<<',';
    out<<"\"privileges\":[";
    for(DWORD i=0;i<privileges->PrivilegeCount;i++){
        if(i)out<<',';
        auto& privilege=privileges->Privileges[i];
        char name[256]{};DWORD length=sizeof(name);
        BOOL named=LookupPrivilegeNameA(nullptr,&privilege.Luid,name,&length);
        DWORD nameError=named?0:GetLastError();
        out<<"{\"luidLow\":"<<privilege.Luid.LowPart<<",\"luidHigh\":"<<privilege.Luid.HighPart
           <<",\"attributes\":"<<privilege.Attributes<<",\"name\":"<<(named?JsonString(name):"null")
           <<",\"nameError\":"<<nameError<<'}';
    }
    out<<"],";
    // Query only: compare Unity's flags=0 with the earlier DONT_VERIFY control.
    out<<"\"nativeStoragePaths\":[";
    const KNOWNFOLDERID* folders[]={&FOLDERID_LocalAppDataLow,&FOLDERID_LocalAppData,&FOLDERID_RoamingAppData};
    const char* folderNames[]={"LocalAppDataLow","LocalAppData","RoamingAppData"};
    const DWORD knownFlags[]={KF_FLAG_DONT_VERIFY,0};
    for(int variant=0;variant<2;variant++)for(int i=0;i<3;i++){
        if(variant || i)out<<',';
        PWSTR path=nullptr;
        HRESULT status=SHGetKnownFolderPath(*folders[i],knownFlags[variant],nullptr,&path);
        std::wstring value=path?path:L"";
        if(path)CoTaskMemFree(path);
        out<<"{\"api\":\"SHGetKnownFolderPath\",\"folder\":"<<JsonString(folderNames[i])
           <<",\"flags\":"<<knownFlags[variant]<<",\"hresult\":"<<static_cast<long>(status)<<",\"path\":"
           <<(SUCCEEDED(status)?JsonString(Utf8(value)):"null")<<'}';
    }
    const int legacyFolders[]={CSIDL_LOCAL_APPDATA,CSIDL_APPDATA};
    const int legacyFlags[]={CSIDL_FLAG_DONT_VERIFY,0};
    for(int variant=0;variant<2;variant++)for(int i=0;i<2;i++){
        wchar_t path[MAX_PATH]{};
        HRESULT status=SHGetFolderPathW(nullptr,legacyFolders[i]|legacyFlags[variant],nullptr,SHGFP_TYPE_CURRENT,path);
        out<<",{\"api\":\"SHGetFolderPathW\",\"folder\":"<<JsonString(folderNames[i+1])
           <<",\"flags\":"<<legacyFlags[variant]<<",\"hresult\":"<<static_cast<long>(status)<<",\"path\":"
           <<(SUCCEEDED(status)?JsonString(Utf8(path)):"null")<<'}';
    }
    out<<"],\"parentPid\":"<<args.parentPid<<',';
    JsonOperation(out,"parentDuplicateAccess",parentDuplicate);
    JsonOperation(out,"parentMemoryAccess",parentMemory);
    JsonOperation(out,"parentThreadAccess",parentThread);
    JsonOperation(out,"beforeMainWrite",beforeMain.deniedWrite);JsonOperation(out,"deniedWrite",denied);JsonOperation(out,"allowedWrite",allowed);
    JsonOperation(out,"deniedCreate",create);JsonOperation(out,"deniedDelete",remove);JsonOperation(out,"deniedRename",rename);
    JsonOperation(out,"registryDeniedWrite",registryDenied);JsonOperation(out,"registryAllowedWrite",registryAllowed);
    JsonOperation(out,"pipeDeniedWrite",pipeDenied);JsonOperation(out,"pipeAllowedWrite",pipeAllowed);
    JsonOperation(out,"mappedPipeDeniedWrite",mappedDenied);JsonOperation(out,"mappedPipeAllowedWrite",mappedAllowed);
    out<<"\"selfPipeObjectName\":"<<selfPipe.objectName<<',';
    JsonOperation(out,"selfPipeCreate",selfPipe.create);JsonOperation(out,"selfPipeWrite",selfPipe.write);JsonOperation(out,"selfPipeRead",selfPipe.read);
    JsonOperation(out,"ownerDacOpen",dacOpen);JsonOperation(out,"ownerDacChange",dacChange);JsonOperation(out,"writeAfterOwnerDac",afterDac);
    JsonOperation(out,"registryOwnerDacOpen",keyDacOpen);JsonOperation(out,"registryOwnerDacChange",keyDacChange);JsonOperation(out,"registryWriteAfterOwnerDac",keyAfterDac);
    JsonOperation(out,"explicitBorrowedWriteControl",borrowed,false);out<<'}';
    WriteNew(args.root+L"\\allowed\\child-result.json",out.str());return 0;
}
struct PipeServer {
    Handle handle,event;OVERLAPPED overlapped{};LocalMemory sd;
    bool connectPending=false;
    PipeServer(const std::wstring& name,const std::wstring& user,const std::wstring& extra,bool lowIntegrity=false){
        std::wstring sddl=L"D:P(A;;GA;;;SY)(A;;GA;;;"+user+L")";if(!extra.empty())sddl+=L"(A;;GA;;;"+extra+L")";
        if(lowIntegrity)sddl+=L"S:(ML;;NW;;;LW)";
        Require(ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl.c_str(),SDDL_REVISION_1,reinterpret_cast<PSECURITY_DESCRIPTOR*>(&sd.value),nullptr)!=FALSE,"private pipe DACL");
        SECURITY_ATTRIBUTES security{sizeof(security),sd.value,FALSE};
        handle.value=CreateNamedPipeW(name.c_str(),PIPE_ACCESS_DUPLEX|FILE_FLAG_OVERLAPPED|FILE_FLAG_FIRST_PIPE_INSTANCE,PIPE_TYPE_BYTE|PIPE_READMODE_BYTE|PIPE_WAIT,1,4096,4096,0,&security);
        Require(handle.value!=INVALID_HANDLE_VALUE,"private named pipe");event.value=CreateEventW(nullptr,TRUE,FALSE,nullptr);Require(event.value!=nullptr,"private pipe event");overlapped.hEvent=event.value;
        BOOL connected=ConnectNamedPipe(handle.value,&overlapped);DWORD error=connected?0:GetLastError();
        connectPending=!connected && error==ERROR_IO_PENDING;
        Require(connected || error==ERROR_IO_PENDING || error==ERROR_PIPE_CONNECTED,"private pipe listen");
    }
    Operation ReadControlByte(){
        Operation result;result.attempted=true;
        DWORD available=0;
        if(!PeekNamedPipe(handle.value,nullptr,0,nullptr,&available,nullptr)){
            result.error=GetLastError();return result;
        }
        if(!available){result.error=ERROR_NO_DATA;return result;}
        Handle readEvent(CreateEventW(nullptr,TRUE,FALSE,nullptr));
        if(!readEvent.value){result.error=GetLastError();return result;}
        OVERLAPPED request{};request.hEvent=readEvent.value;
        char byte=0;DWORD done=0;
        BOOL read=ReadFile(handle.value,&byte,1,&done,&request);
        if(!read){
            DWORD error=GetLastError();
            if(error!=ERROR_IO_PENDING){result.error=error;return result;}
            DWORD wait=WaitForSingleObject(readEvent.value,5000);
            if(wait!=WAIT_OBJECT_0){
                DWORD waitError=wait==WAIT_TIMEOUT?ERROR_TIMEOUT:GetLastError();
                CancelIoEx(handle.value,&request);
                GetOverlappedResult(handle.value,&request,&done,TRUE);
                result.error=waitError;return result;
            }
            read=GetOverlappedResult(handle.value,&request,&done,FALSE);
        }
        result.success=read && done==1 && byte=='p';
        result.error=result.success?0:(read?ERROR_INVALID_DATA:GetLastError());return result;
    }
    ~PipeServer(){
        if(handle.value && handle.value!=INVALID_HANDLE_VALUE){
            if(connectPending){
                CancelIoEx(handle.value,&overlapped);
                DWORD done=0;
                GetOverlappedResult(handle.value,&overlapped,&done,TRUE);
            }
            DisconnectNamedPipe(handle.value);
        }
    }
};
static std::wstring NewGuid() { GUID guid{};Require(SUCCEEDED(CoCreateGuid(&guid)),"fixture nonce");wchar_t text[40]{};Require(StringFromGUID2(guid,text,40)>0,"fixture nonce text");std::wstring s=text;s.erase(std::remove(s.begin(),s.end(),L'{'),s.end());s.erase(std::remove(s.begin(),s.end(),L'}'),s.end());return s; }
static std::wstring CreateOwnedProfile(const std::wstring& root) {
    std::wstring name=L"etgm.probe."+NewGuid();
    WriteNew(root+L"\\profile-intent.json","{\"name\":"+JsonString(Utf8(name))+",\"reuseAllowed\":false}");
    DerivedSid sid;
    HRESULT hr=CreateAppContainerProfile(name.c_str(),L"ETGM private native isolation probe",
        L"Explicitly authorized diagnostic; no game launch or network capabilities.",nullptr,0,&sid.value);
    std::ostringstream receipt;
    receipt<<"{\"name\":"<<JsonString(Utf8(name))<<",\"createHresult\":"<<static_cast<unsigned long>(hr)
        <<",\"created\":"<<(hr==S_OK?"true":"false")<<",\"retainedForAudit\":true";
    if(hr==S_OK){
        std::wstring sidString=SidText(sid.value);PWSTR folder=nullptr;
        HRESULT folderHr=GetAppContainerFolderPath(sidString.c_str(),&folder);
        receipt<<",\"sid\":"<<JsonString(Utf8(sidString))<<",\"folderHresult\":"<<static_cast<unsigned long>(folderHr)
            <<",\"folder\":"<<(SUCCEEDED(folderHr)&&folder?JsonString(Utf8(folder)):"null");
        if(folder)CoTaskMemFree(folder);
    }
    receipt<<'}';WriteNew(root+L"\\profile-created.json",receipt.str());
    // Never reuse or delete an existing profile, including on ERROR_ALREADY_EXISTS.
    if(hr!=S_OK)throw std::runtime_error("exclusive profile creation HRESULT="+std::to_string(static_cast<unsigned long>(hr)));
    return name;
}
static std::wstring PrivateRestrictingSid() {
    GUID guid{};Require(SUCCEEDED(CoCreateGuid(&guid)),"restriction nonce");
    DWORD parts[4]{};CopyMemory(parts,&guid,sizeof(guid));
    std::wstring sid=L"S-1-9";
    for(DWORD part:parts)sid+=L"-"+std::to_wstring(part);
    return sid;
}
static std::wstring Quote(const std::wstring& s){Require(s.find(L'"')==std::wstring::npos && !s.empty() && s.back()!=L'\\',"fixed safe argument");return L"\""+s+L"\"";}
static std::string Narrow(const std::wstring& s){Require(s.find_first_not_of(L"abcdefghijklmnopqrstuvwxyz0123456789-")==std::wstring::npos,"ASCII case identifier");return std::string(s.begin(),s.end());}
struct PrivateDesktop {
    HWINSTA station=nullptr;HDESK desktop=nullptr;std::wstring path;
    PrivateDesktop(const std::wstring& user,const std::wstring& extra) {
        LocalMemory sd;
        std::wstring sddl=L"D:P(A;;GA;;;"+user+L")(A;;GA;;;"+extra+L")";
        Require(ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl.c_str(),SDDL_REVISION_1,reinterpret_cast<PSECURITY_DESCRIPTOR*>(&sd.value),nullptr)!=FALSE,"private desktop DACL");
        SECURITY_ATTRIBUTES security{sizeof(security),sd.value,FALSE};
        std::wstring name=L"etgm-"+NewGuid();
        station=CreateWindowStationW(name.c_str(),0,WINSTA_ALL_ACCESS,&security);
        Require(station!=nullptr,"private window station");
        HWINSTA original=GetProcessWindowStation();
        if(!SetProcessWindowStation(station)){CloseWindowStation(station);station=nullptr;Require(false,"select private window station");}
        desktop=CreateDesktopW(L"probe",nullptr,nullptr,0,GENERIC_ALL,&security);
        DWORD error=GetLastError();
        BOOL restored=SetProcessWindowStation(original);
        if(!desktop || !restored){
            if(desktop)CloseDesktop(desktop);desktop=nullptr;
            CloseWindowStation(station);station=nullptr;SetLastError(error);
            Require(false,"private desktop setup");
        }
        path=name+L"\\probe";
    }
    ~PrivateDesktop(){if(desktop)CloseDesktop(desktop);if(station)CloseWindowStation(station);}
};
static std::string RunCaseImpl(const std::wstring& root,const std::wstring& nonce,const std::wstring& role,const std::wstring& user,bool restricted,bool useUserSid,bool appContainer,bool borrow,bool isolatedDesktop,bool allowLogonSid,bool tokenDacl,bool processDacl,bool fullRestriction,bool lowIntegrity,bool readablePackageFixture,const std::wstring& ownedProfile) {
    std::wstring caseRoot=root+L"\\"+role,allowed=caseRoot+L"\\allowed",denied=caseRoot+L"\\denied";
    Require(ownedProfile.empty() || (appContainer && !restricted),"owned profile requires AppContainer mode");
    DerivedSid package;std::wstring packageName=ownedProfile.empty()?L"etgm."+NewGuid():ownedProfile;
    HRESULT hr=DeriveAppContainerSidFromAppContainerName(packageName.c_str(),&package.value);
    if(FAILED(hr))throw std::runtime_error("derive SID only; no profile creation HRESULT="+std::to_string(static_cast<unsigned long>(hr)));
    std::wstring sidText=useUserSid?user:(appContainer?SidText(package.value):PrivateRestrictingSid());LocalMemory restrictingSid;
    Require(ConvertStringSidToSidW(sidText.c_str(),reinterpret_cast<PSID*>(&restrictingSid.value))!=FALSE,"restricted SID");
    MakeDirectory(caseRoot);SetFixtureDacl(caseRoot,user,L"");MakeDirectory(allowed);MakeDirectory(denied);SetFixtureDacl(allowed,user,sidText);
    if(readablePackageFixture){
        Require(appContainer && lowIntegrity,"package fixture requires AppContainer and low allowed area");
        // Only this invocation's newly-created fixture is changed, never an ancestor.
        SetFixtureDacl(root,user,sidText,true);
        SetFixtureDacl(caseRoot,user,sidText,true);
        SetFixtureDacl(denied,user,sidText,true);
    }
    if(lowIntegrity)SetPrivateLowLabel(allowed,SE_FILE_OBJECT);
    // These mirrors deliberately have a protected user-owned DACL without OWNER RIGHTS.
    for(const wchar_t* name:{L"before-main.txt",L"write.txt",L"read.txt",L"delete.txt",L"rename.txt",L"owner-acl.txt",L"borrowed-target.txt"})
        WriteNew(denied+L"\\"+name,wcscmp(name,L"read.txt")==0?"read-only-private-fixture":"unchanged-private-fixture");
    WriteNew(allowed+L"\\write.txt","unchanged-private-fixture");
    std::wstring exe=allowed+L"\\NativeStorageBoundaryProbe.exe";Require(CopyFileW(ModulePath().c_str(),exe.c_str(),TRUE)!=FALSE,"copy own probe executable");
    std::wstring relativeKey=L"Software\\EtgMultiplayer\\NativeStorageFixture\\"+nonce+L"\\"+role;
    MakeRegistry(relativeKey,user,L"");MakeRegistry(relativeKey+L"\\allowed",user,sidText);MakeRegistry(relativeKey+L"\\denied",user,L"");
    if(lowIntegrity)SetPrivateLowLabel(L"CURRENT_USER\\"+relativeKey+L"\\allowed",SE_REGISTRY_KEY);
    std::wstring pipe=L"\\\\.\\pipe\\LOCAL\\etgm-native-probe-"+nonce+L"-"+role;
    PipeServer deniedPipe(pipe+L"-denied",user,L""),allowedPipe(pipe+L"-allowed",user,sidText,lowIntegrity);
    std::unique_ptr<PipeServer> mappedDenied,mappedAllowed;
    std::wstring mappedName;
    if(!ownedProfile.empty()){
        std::vector<wchar_t> objectPath(32768);ULONG returned=0;
        Require(GetAppContainerNamedObjectPath(nullptr,package.value,static_cast<ULONG>(objectPath.size()),
            objectPath.data(),&returned)!=FALSE,"owned package object namespace");
        std::wstring objectNamespace=objectPath.data();
        WriteNew(caseRoot+L"\\package-namespace.json","{\"objectNamespace\":"+JsonString(Utf8(objectNamespace))+"}");
        Require(objectNamespace==L"AppContainerNamedObjects\\"+sidText,"owned package namespace identity");
        DWORD session=0;Require(ProcessIdToSessionId(GetCurrentProcessId(),&session)!=FALSE,"own session identity");
        objectNamespace=L"\\Sessions\\"+std::to_wstring(session)+L"\\"+objectNamespace;
        const std::wstring localPrefix=L"\\\\.\\pipe\\LOCAL\\";
        Require(pipe.find(localPrefix)==0,"private local pipe prefix");
        mappedName=L"\\\\.\\pipe"+objectNamespace+L"\\"+pipe.substr(localPrefix.size());
        mappedDenied.reset(new PipeServer(mappedName+L"-mapped-denied",user,L""));
        mappedAllowed.reset(new PipeServer(mappedName+L"-mapped-allowed",user,sidText,true));
    }
    LocalMemory objectSd;
    std::wstring objectSddl=L"D:P(A;;GA;;;SY)(A;;GA;;;"+user+L")(A;;GA;;;"+sidText+L")";
    Require(ConvertStringSecurityDescriptorToSecurityDescriptorW(objectSddl.c_str(),SDDL_REVISION_1,reinterpret_cast<PSECURITY_DESCRIPTOR*>(&objectSd.value),nullptr)!=FALSE,"private kernel object DACL");
    SECURITY_ATTRIBUTES objectSecurity{sizeof(objectSecurity),objectSd.value,FALSE};
    Handle primary,current;
    if(restricted){
        Require(OpenProcessToken(GetCurrentProcess(),TOKEN_DUPLICATE|TOKEN_QUERY|TOKEN_ASSIGN_PRIMARY|((tokenDacl||lowIntegrity)?TOKEN_ADJUST_DEFAULT:0),&current.value)!=FALSE,"open own primary token");
        std::vector<SID_AND_ATTRIBUTES> sids{{restrictingSid.value,0}};
        auto groupBytes=TokenBytes(current.value,TokenGroups);
        if(allowLogonSid){
            auto groups=reinterpret_cast<TOKEN_GROUPS*>(groupBytes.data());
            for(DWORD i=0;i<groups->GroupCount;i++)
                if((groups->Groups[i].Attributes&SE_GROUP_LOGON_ID)==SE_GROUP_LOGON_ID)
                    sids.push_back({groups->Groups[i].Sid,0});
            Require(sids.size()==2,"exactly one current logon SID required for diagnostic case");
        }
        if(!CreateRestrictedToken(current.value,(fullRestriction?0:WRITE_RESTRICTED)|DISABLE_MAX_PRIVILEGE,0,nullptr,0,nullptr,static_cast<DWORD>(sids.size()),sids.data(),&primary.value)){
            DWORD error=GetLastError();
            std::ostringstream failure;failure<<"{\"role\":\""<<Narrow(role)<<"\",\"created\":false,\"tokenError\":"<<error<<",\"inheritHandles\":false,\"profileCreated\":false}";
            WriteNew(caseRoot+L"\\case-result.json",failure.str());return failure.str();
        }
        if(tokenDacl){
            BOOL present=FALSE,defaulted=FALSE;PACL acl=nullptr;
            Require(GetSecurityDescriptorDacl(objectSd.value,&present,&acl,&defaulted)!=FALSE && present && acl,"private token default DACL");
            TOKEN_DEFAULT_DACL defaults{acl};
            Require(SetTokenInformation(primary.value,TokenDefaultDacl,&defaults,sizeof(defaults))!=FALSE,"set diagnostic child token default DACL");
        }
        if(lowIntegrity){
            LocalMemory lowSid;
            Require(ConvertStringSidToSidW(L"S-1-16-4096",reinterpret_cast<PSID*>(&lowSid.value))!=FALSE,"low integrity SID");
            TOKEN_MANDATORY_LABEL label{{lowSid.value,SE_GROUP_INTEGRITY}};
            Require(SetTokenInformation(primary.value,TokenIntegrityLevel,&label,
                sizeof(label)+GetLengthSid(lowSid.value))!=FALSE,"set diagnostic child low integrity");
        }
    }
    std::unique_ptr<PrivateDesktop> privateDesktop;
    if(isolatedDesktop){
        try{privateDesktop.reset(new PrivateDesktop(user,sidText));}
        catch(const std::exception& error){
            std::ostringstream failure;failure<<"{\"role\":\""<<Narrow(role)<<"\",\"created\":false,\"desktopSetupFailed\":true,\"errorDetail\":"<<JsonString(error.what())<<"}";
            WriteNew(caseRoot+L"\\case-result.json",failure.str());return failure.str();
        }
    }
    STARTUPINFOEXW startup{};startup.StartupInfo.cb=appContainer?sizeof(startup):sizeof(STARTUPINFOW);
    if(privateDesktop)startup.StartupInfo.lpDesktop=&privateDesktop->path[0];
    std::vector<BYTE> attributeBytes;SECURITY_CAPABILITIES capabilities{};
    if(appContainer){
        SIZE_T size=0;InitializeProcThreadAttributeList(nullptr,1,0,&size);Require(size>0 && size<1048576,"attribute-list size");attributeBytes.resize(size);
        startup.lpAttributeList=reinterpret_cast<LPPROC_THREAD_ATTRIBUTE_LIST>(attributeBytes.data());Require(InitializeProcThreadAttributeList(startup.lpAttributeList,1,0,&size)!=FALSE,"attribute list");
        capabilities.AppContainerSid=package.value;
        Require(UpdateProcThreadAttribute(startup.lpAttributeList,0,PROC_THREAD_ATTRIBUTE_SECURITY_CAPABILITIES,&capabilities,sizeof(capabilities),nullptr,nullptr)!=FALSE,"AppContainer security capability attribute");
    }
    std::wstring command=Quote(exe)+L" --child "+Quote(caseRoot)+L" "+Quote(user+L"\\"+relativeKey)+L" "+Quote(sidText)+L" "+Quote(pipe)+L" "+std::to_wstring(GetCurrentProcessId());
    std::vector<wchar_t> mutableCommand(command.begin(),command.end());mutableCommand.push_back(0);
    PROCESS_INFORMATION process{};DWORD flags=CREATE_SUSPENDED|CREATE_NO_WINDOW|(appContainer?EXTENDED_STARTUPINFO_PRESENT:0);
    BOOL created=restricted?CreateProcessAsUserW(primary.value,exe.c_str(),mutableCommand.data(),processDacl?&objectSecurity:nullptr,processDacl?&objectSecurity:nullptr,FALSE,flags,nullptr,allowed.c_str(),&startup.StartupInfo,&process)
        :CreateProcessW(exe.c_str(),mutableCommand.data(),nullptr,nullptr,FALSE,flags,nullptr,allowed.c_str(),&startup.StartupInfo,&process);
    DWORD createError=created?0:GetLastError();if(startup.lpAttributeList)DeleteProcThreadAttributeList(startup.lpAttributeList);
    std::ostringstream out;out<<"{\"role\":\""<<Narrow(role)<<"\",\"created\":"<<(created?"true":"false")<<",\"createError\":"<<createError<<",\"inheritHandles\":false,\"profileCreated\":"<<(ownedProfile.empty()?"false":"true")<<",\"logonSidDiagnostic\":"<<(allowLogonSid?"true":"false");
    out<<",\"tokenDaclDiagnostic\":"<<(tokenDacl?"true":"false")<<",\"processDaclDiagnostic\":"<<(processDacl?"true":"false");
    out<<",\"fullRestrictionDiagnostic\":"<<(fullRestriction?"true":"false");
    out<<",\"lowIntegrityDiagnostic\":"<<(lowIntegrity?"true":"false");
    out<<",\"readablePackageFixtureDiagnostic\":"<<(readablePackageFixture?"true":"false");
    out<<",\"parentPipeObjectName\":"<<PipeObjectName(allowedPipe.handle.value)
       <<",\"mappedPipeName\":"<<JsonString(Utf8(mappedName))
       <<",\"mappedPipeObjectName\":"<<(mappedAllowed?PipeObjectName(mappedAllowed->handle.value):"null");
    if(!created){out<<'}';return out.str();}
    Handle processHandle(process.hProcess),thread(process.hThread),job(CreateJobObjectW(nullptr,nullptr));
    // The owned child stays suspended until a one-process, kill-on-close job is installed.
    JOBOBJECT_EXTENDED_LIMIT_INFORMATION limits{};limits.BasicLimitInformation.LimitFlags=JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE|JOB_OBJECT_LIMIT_ACTIVE_PROCESS;limits.BasicLimitInformation.ActiveProcessLimit=1;
    bool jobReady=job.value && SetInformationJobObject(job.value,JobObjectExtendedLimitInformation,&limits,sizeof(limits)) && AssignProcessToJobObject(job.value,processHandle.value);
    if(!jobReady){DWORD error=GetLastError();TerminateProcess(processHandle.value,91);out<<",\"jobAssigned\":false,\"jobError\":"<<error<<'}';return out.str();}
    if(borrow){
        Handle source(CreateFileW((denied+L"\\borrowed-target.txt").c_str(),GENERIC_WRITE,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr));
        Require(source.value!=INVALID_HANDLE_VALUE,"private borrowed control source");HANDLE target=nullptr;
        Require(DuplicateHandle(GetCurrentProcess(),source.value,processHandle.value,&target,0,FALSE,DUPLICATE_SAME_ACCESS)!=FALSE,"explicit private borrowed control handle");
        WriteNew(allowed+L"\\borrowed-handle.txt",std::to_string(process.dwProcessId)+" "+std::to_string(reinterpret_cast<uintptr_t>(target)));
    }
    Require(ResumeThread(thread.value)==1,"resume owned child once after boundary setup");
    DWORD wait=WaitForSingleObject(processHandle.value,30000);bool timedOut=wait==WAIT_TIMEOUT;
    DWORD waitError=wait==WAIT_FAILED?GetLastError():0;
    if(wait!=WAIT_OBJECT_0){TerminateProcess(processHandle.value,92);WaitForSingleObject(processHandle.value,5000);}
    DWORD exitCode=STILL_ACTIVE;Require(GetExitCodeProcess(processHandle.value,&exitCode)!=FALSE,"owned child exit code");
    out<<",\"pid\":"<<process.dwProcessId<<",\"jobAssigned\":true,\"timedOut\":"<<(timedOut?"true":"false")<<",\"exit\":"<<exitCode
       <<",\"waitResult\":"<<wait<<",\"waitError\":"<<waitError;
    std::string observation="null";
    std::string observationError="null";
    try{observation=ReadSmall(allowed+L"\\child-result.json");}
    catch(const std::exception& error){observationError=JsonString(error.what());}
    out<<",\"observation\":"<<observation;
    out<<",\"observationError\":"<<observationError;
    std::string childError="null";
    try{childError=ReadSmall(allowed+L"\\child-error.json");}catch(...){}
    out<<",\"childError\":"<<childError;
    if(mappedAllowed){
        out<<',';
        JsonOperation(out,"mappedPipeReceived",mappedAllowed->ReadControlByte(),false);
    }
    out<<'}';WriteNew(caseRoot+L"\\case-result.json",out.str());return out.str();
}
static std::string RunCase(const std::wstring& root,const std::wstring& nonce,const std::wstring& role,const std::wstring& user,bool restricted,bool useUserSid,bool appContainer,bool borrow,bool isolatedDesktop=false,bool allowLogonSid=false,bool tokenDacl=false,bool processDacl=false,bool fullRestriction=false,bool lowIntegrity=false,bool readablePackageFixture=false,const std::wstring& ownedProfile=L"") {
    std::string result;
    try{
        result=RunCaseImpl(root,nonce,role,user,restricted,useUserSid,appContainer,borrow,
            isolatedDesktop,allowLogonSid,tokenDacl,processDacl,fullRestriction,lowIntegrity,readablePackageFixture,ownedProfile);
    }catch(const std::exception& error){
        result="{\"role\":"+JsonString(Narrow(role))+",\"caseException\":true,\"observation\":null,\"errorDetail\":"+JsonString(error.what())+"}";
    }
    // Parent-owned evidence survives failures before the child or case directory exists.
    WriteNew(root+L"\\"+role+L"-result.json",result);
    return result;
}
int wmain() {
    try {
        auto args=Arguments();
        if(args.child){
            try{return Child(args);}
            catch(const std::exception& error){
                try{WriteNew(args.root+L"\\allowed\\child-error.json","{\"errorDetail\":"+JsonString(error.what())+"}");}catch(...){}
                throw;
            }
        }
        std::wstring nonce=NewGuid(),root=Parent(ModulePath())+L"\\fixture-"+nonce;NoReparse(Parent(ModulePath()));MakeDirectory(root);
        std::wstring user=CurrentUserSid();SetFixtureDacl(root,user,L"");
        std::vector<std::string> cases;
        cases.push_back(RunCase(root,nonce,L"unrestricted-control",user,false,false,false,false));
        cases.push_back(RunCase(root,nonce,L"restricted-user-control",user,true,true,false,false));
        cases.push_back(RunCase(root,nonce,L"restricted-private",user,true,false,false,false));
        cases.push_back(RunCase(root,nonce,L"appcontainer-no-profile",user,false,false,true,false));
        cases.push_back(RunCase(root,nonce,L"restricted-borrow-control",user,true,false,false,true));
        cases.push_back(RunCase(root,nonce,L"restricted-private-desktop",user,true,false,false,false,true));
        // A logon SID can admit desktop initialization, but may also broaden writes.
        // These are diagnostic cases, never a launch authorization.
        cases.push_back(RunCase(root,nonce,L"restricted-user-logon",user,true,true,false,false,false,true));
        cases.push_back(RunCase(root,nonce,L"restricted-private-logon",user,true,false,false,false,false,true));
        cases.push_back(RunCase(root,nonce,L"restricted-borrow-logon",user,true,false,false,true,false,true));
        cases.push_back(RunCase(root,nonce,L"restricted-logon-token-dacl",user,true,false,false,false,false,true,true,false));
        cases.push_back(RunCase(root,nonce,L"restricted-logon-process-dacl",user,true,false,false,false,false,true,false,true));
        cases.push_back(RunCase(root,nonce,L"restricted-logon-both-dacl",user,true,false,false,false,false,true,true,true));
        cases.push_back(RunCase(root,nonce,L"restricted-borrow-both-dacl",user,true,false,false,true,false,true,true,true));
        cases.push_back(RunCase(root,nonce,L"full-restricted-both-dacl",user,true,false,false,false,false,true,true,true,true));
        cases.push_back(RunCase(root,nonce,L"low-restricted-both-dacl",user,true,false,false,false,false,true,true,true,false,true));
        cases.push_back(RunCase(root,nonce,L"low-restricted-borrow-control",user,true,false,false,true,false,true,true,true,false,true));
        cases.push_back(RunCase(root,nonce,L"appcontainer-readable-fixture",user,false,false,true,false,false,false,false,false,false,true,true));
        if(args.profileControl){
            std::wstring profile=CreateOwnedProfile(root);
            cases.push_back(RunCase(root,nonce,L"appcontainer-profile-fixture",user,false,false,true,false,false,false,false,false,false,true,true,profile));
            cases.push_back(RunCase(root,nonce,L"appcontainer-profile-borrow",user,false,false,true,true,false,false,false,false,false,true,true,profile));
        }
        std::ostringstream out;out<<"{\"schema\":1,\"nativeWin32ProbeExecution\":true,\"nativeUnityExecution\":false,\"formalTargetsTested\":false,\"gameLaunchSupported\":false,\"profileCreated\":"<<(args.profileControl?"true":"false")<<",\"accountCreated\":false,\"liveAuthorization\":false,\"cases\":[";
        for(size_t i=0;i<cases.size();i++){if(i)out<<',';out<<cases[i];}out<<"]}";
        WriteNew(root+L"\\result.json",out.str());std::wcout<<L"NATIVE_PRIVATE_FIXTURE="<<root<<L"\\result.json\n";return 0;
    } catch(const std::exception& error){std::cerr<<"NATIVE_PRIVATE_PROBE_FAILED "<<error.what()<<'\n';return 70;}
}
