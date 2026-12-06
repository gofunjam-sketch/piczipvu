#pragma once

#include <guiddef.h>

// D-014: "우클릭 → PicZipVu로 열기" 컨텍스트 메뉴 항목의 CLSID.
// Package.appxmanifest의 com:Class와 반드시 동일해야 한다.
// { 89D43F13-9553-4EC0-B947-DB36FC960947 }
DEFINE_GUID(CLSID_PicZipVuExplorerCommand,
    0x89d43f13, 0x9553, 0x4ec0, 0xb9, 0x47, 0xdb, 0x36, 0xfc, 0x96, 0x09, 0x47);
