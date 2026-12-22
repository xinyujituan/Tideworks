#import <Foundation/Foundation.h>
#import <Security/Security.h>
#import <CommonCrypto/CommonDigest.h>
#include <string.h>

// The keychain service is app-specific. No credentials are written to
// preferences or forwarded to iCloud. The installation marker is random,
// non-secret, and excluded from device backups.
static NSMutableDictionary *StarportQuery(int slot)
{
    if (slot != 0 && slot != 1) return nil;
    NSString *bundle = [NSBundle mainBundle].bundleIdentifier;
    if (!bundle.length) return nil;
    NSString *service = [bundle stringByAppendingString:@".starport.secure.v1"];
    return [NSMutableDictionary dictionaryWithDictionary:@{
        (__bridge id)kSecClass:(__bridge id)kSecClassGenericPassword,
        (__bridge id)kSecAttrService:service,
        (__bridge id)kSecAttrAccount:(slot == 0 ? @"session" : @"practice"),
        (__bridge id)kSecAttrSynchronizable:@NO
    }];
}

static NSData *StarportInstallation(BOOL create)
{
    NSFileManager *fm = [NSFileManager defaultManager];
    NSURL *root = [fm URLForDirectory:NSApplicationSupportDirectory inDomain:NSUserDomainMask
                   appropriateForURL:nil create:create error:nil];
    if (root == nil) return nil;
    NSURL *dir = [root URLByAppendingPathComponent:@"StarportDevice" isDirectory:YES];
    if (create && (![fm createDirectoryAtURL:dir withIntermediateDirectories:YES attributes:nil error:nil] ||
                  ![dir setResourceValue:@YES forKey:NSURLIsExcludedFromBackupKey error:nil])) return nil;
    NSURL *path = [dir URLByAppendingPathComponent:@"installation"];
    NSData *tag = [NSData dataWithContentsOfURL:path options:0 error:nil];
    if (tag.length == 32) return tag;
    if (!create || [fm fileExistsAtPath:path.path]) return nil;
    NSMutableData *fresh = [NSMutableData dataWithLength:32];
    if (SecRandomCopyBytes(kSecRandomDefault,32,(uint8_t *)fresh.mutableBytes) != errSecSuccess) return nil;
    if (![fresh writeToURL:path options:(NSDataWritingAtomic|NSDataWritingFileProtectionComplete) error:nil]) return nil;
    return fresh;
}

static NSData *StarportBinding(int slot, const uint8_t *scope, int size, BOOL write)
{
    if (!scope || size < 1 || size > 4096) return nil;
    NSData *tag = StarportInstallation(write);
    if (tag.length != 32) return nil;
    NSMutableData *source = [NSMutableData dataWithData:tag];
    uint8_t header[2] = {1,(uint8_t)slot};
    [source appendBytes:header length:sizeof(header)];
    [source appendBytes:scope length:(NSUInteger)size];
    unsigned char digest[CC_SHA256_DIGEST_LENGTH];
    CC_SHA256(source.bytes,(CC_LONG)source.length,digest);
    [source resetBytesInRange:NSMakeRange(0,source.length)];
    return [NSData dataWithBytes:digest length:sizeof(digest)];
}

extern "C" int StarportSessionSave(int slot,const uint8_t *scope,int size,const uint8_t *data,int length)
{
    @autoreleasepool {
        NSMutableDictionary *query = StarportQuery(slot);
        if (!query || !data || length < 1 || length > 8192) return 0;
        NSData *binding = StarportBinding(slot,scope,size,YES);
        if (!binding) return 0;
        NSMutableData *value = [NSMutableData dataWithData:binding];
        [value appendBytes:data length:(NSUInteger)length];
        NSDictionary *properties = @{
            (__bridge id)kSecAttrAccessible:(__bridge id)kSecAttrAccessibleWhenUnlockedThisDeviceOnly,
            (__bridge id)kSecValueData:value
        };
        OSStatus status = SecItemUpdate((__bridge CFDictionaryRef)query,(__bridge CFDictionaryRef)properties);
        if (status == errSecItemNotFound) {
            [query addEntriesFromDictionary:properties];
            status = SecItemAdd((__bridge CFDictionaryRef)query,NULL);
        }
        [value resetBytesInRange:NSMakeRange(0,value.length)];
        return status == errSecSuccess ? 1 : 0;
    }
}

extern "C" int StarportSessionLoad(int slot,const uint8_t *scope,int size,uint8_t *out,int capacity)
{
    @autoreleasepool {
        NSMutableDictionary *query = StarportQuery(slot);
        if (!query || !out || capacity < 1 || capacity > 8192) return 0;
        NSData *binding = StarportBinding(slot,scope,size,NO);
        if (!binding) return 0;
        query[(__bridge id)kSecReturnData] = @YES;
        query[(__bridge id)kSecMatchLimit] = (__bridge id)kSecMatchLimitOne;
        CFTypeRef result = NULL;
        OSStatus status = SecItemCopyMatching((__bridge CFDictionaryRef)query,&result);
        int copied = 0;
        if (status == errSecSuccess && result && CFGetTypeID(result) == CFDataGetTypeID()) {
            CFDataRef value = (CFDataRef)result;
            CFIndex n = CFDataGetLength(value)-CC_SHA256_DIGEST_LENGTH;
            const UInt8 *ptr = CFDataGetBytePtr(value);
            if (ptr && n>0 && n<=capacity && memcmp(ptr,binding.bytes,CC_SHA256_DIGEST_LENGTH)==0) {
                memcpy(out,ptr+CC_SHA256_DIGEST_LENGTH,(size_t)n);
                copied=(int)n;
            }
        }
        if (result) CFRelease(result);
        return copied;
    }
}

extern "C" int StarportSessionErase(int slot)
{
    @autoreleasepool {
        NSMutableDictionary *query = StarportQuery(slot);
        if (!query) return 0;
        OSStatus status = SecItemDelete((__bridge CFDictionaryRef)query);
        return status == errSecSuccess || status == errSecItemNotFound ? 1 : 0;
    }
}
