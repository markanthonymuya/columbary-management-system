using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Columbary.Infrastructure;

internal sealed record VerifiedGoogleIdentity(string Subject,string Email,string DisplayName);

internal static class GoogleOAuthIdentity
{
    private const string AuthorizationEndpoint="https://accounts.google.com/o/oauth2/v2/auth";
    private const string TokenEndpoint="https://oauth2.googleapis.com/token";
    private const string JwksEndpoint="https://www.googleapis.com/oauth2/v3/certs";

    public static async Task<VerifiedGoogleIdentity> SignInAsync(string clientConfigurationPath,CancellationToken cancellationToken)
    {
        var (clientId,clientSecret)=LoadClientConfiguration(clientConfigurationPath);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var listener=new HttpListener();var port=FreePort();var redirect=$"http://127.0.0.1:{port}/";listener.Prefixes.Add(redirect);listener.Start();
        HttpListenerContext? context=null;
        try
        {
            var verifier=Base64Url(RandomNumberGenerator.GetBytes(48));
            var challenge=Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            var state=Base64Url(RandomNumberGenerator.GetBytes(24));var nonce=Base64Url(RandomNumberGenerator.GetBytes(24));
            var url=AuthorizationEndpoint+"?"+Form(new Dictionary<string,string>{{"client_id",clientId},{"redirect_uri",redirect},{"response_type","code"},{"scope","openid email profile"},{"code_challenge",challenge},{"code_challenge_method","S256"},{"state",state},{"nonce",nonce},{"prompt","select_account"}});
            Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
            context=await listener.GetContextAsync().WaitAsync(timeout.Token);var query=ParseQuery(context.Request.Url?.Query);
            if(query.TryGetValue("error",out var oauthError))throw new InvalidOperationException($"Google sign-in failed: {oauthError}");
            if(!query.TryGetValue("state",out var returnedState)||returnedState!=state)throw new InvalidOperationException("Google sign-in state validation failed.");
            if(!query.TryGetValue("code",out var code)||string.IsNullOrWhiteSpace(code))throw new InvalidOperationException("Google did not return an authorization code.");
            var tokenValues=new Dictionary<string,string>{{"client_id",clientId},{"client_secret",clientSecret},{"code",code},{"code_verifier",verifier},{"redirect_uri",redirect},{"grant_type","authorization_code"}};
            using var http=new HttpClient();using var tokenResponse=await http.PostAsync(TokenEndpoint,new FormUrlEncodedContent(tokenValues),timeout.Token);var tokenJson=await tokenResponse.Content.ReadAsStringAsync(timeout.Token);if(!tokenResponse.IsSuccessStatusCode)throw new InvalidOperationException("Google token exchange failed: "+TokenError(tokenJson));
            using var tokens=JsonDocument.Parse(tokenJson);if(!tokens.RootElement.TryGetProperty("id_token",out var tokenElement))throw new InvalidOperationException("Google did not return an identity token.");
            var identity=await VerifyIdTokenAsync(tokenElement.GetString()!,clientId,nonce,http,timeout.Token);
            await RespondAsync(context,"Google identity verified. Returning to the Columbary Management System…",timeout.Token,true);
            context=null;
            return identity;
        }
        catch(OperationCanceledException exception){if(context is not null)await RespondAsync(context,"Google sign-in timed out or was cancelled.",CancellationToken.None);throw new InvalidOperationException("Google sign-in timed out or was cancelled.",exception);}
        catch(Exception exception){if(context is not null)await RespondAsync(context,$"Google sign-in could not be completed: {exception.Message}",CancellationToken.None);throw;}
        finally{if(listener.IsListening)listener.Stop();listener.Close();}
    }

    private static (string ClientId,string ClientSecret) LoadClientConfiguration(string path)
    {
        if(!File.Exists(path))throw new InvalidOperationException("Google sign-in configuration is missing. Reinstall the application or restore google-oauth-client.json.");
        using var document=JsonDocument.Parse(File.ReadAllText(path));
        if(!document.RootElement.TryGetProperty("installed",out var installed))throw new InvalidOperationException("The Google OAuth configuration must be a Desktop app credential.");
        var clientId=installed.TryGetProperty("client_id",out var id)?id.GetString():null;
        var clientSecret=installed.TryGetProperty("client_secret",out var secret)?secret.GetString():null;
        if(string.IsNullOrWhiteSpace(clientId)||string.IsNullOrWhiteSpace(clientSecret))throw new InvalidOperationException("The Google OAuth Desktop credential is incomplete.");
        return(clientId,clientSecret);
    }

    private static string TokenError(string json)
    {
        try{using var document=JsonDocument.Parse(json);var root=document.RootElement;if(root.TryGetProperty("error_description",out var description))return description.GetString()??"Unknown Google response.";if(root.TryGetProperty("error",out var error))return error.GetString()??"Unknown Google response.";}catch(JsonException){}
        return "Google rejected the authorization request.";
    }

    private static async Task RespondAsync(HttpListenerContext context,string message,CancellationToken cancellationToken,bool closeTab=false)
    {
        var closeScript=closeTab?"<script>setTimeout(function(){window.close();},350);setTimeout(function(){document.getElementById('fallback').hidden=false;},1200);</script>":"";
        var fallback=closeTab?"<div id='fallback' hidden><p>Your browser prevented this tab from closing automatically.</p><button onclick='window.close()' style='font:inherit;padding:10px 18px'>Close this tab</button><p>If it remains open, press <strong>Ctrl+W</strong>. The program has already resumed.</p></div>":"";
        var responseBytes=Encoding.UTF8.GetBytes($"<!doctype html><html><head><meta charset='utf-8'><title>Columbary Management System</title></head><body style='font-family:Segoe UI;padding:40px'><h2>{WebUtility.HtmlEncode(message)}</h2>{fallback}{closeScript}</body></html>");
        context.Response.ContentType="text/html; charset=utf-8";context.Response.ContentLength64=responseBytes.Length;
        await context.Response.OutputStream.WriteAsync(responseBytes,cancellationToken);context.Response.Close();
    }

    private static async Task<VerifiedGoogleIdentity> VerifyIdTokenAsync(string token,string clientId,string nonce,HttpClient http,CancellationToken cancellationToken)
    {
        var parts=token.Split('.');if(parts.Length!=3)throw new InvalidOperationException("Google returned an invalid identity token.");
        using var header=JsonDocument.Parse(Base64UrlDecode(parts[0]));using var payload=JsonDocument.Parse(Base64UrlDecode(parts[1]));
        if(header.RootElement.GetProperty("alg").GetString()!="RS256")throw new InvalidOperationException("Unsupported Google identity signature algorithm.");var kid=header.RootElement.GetProperty("kid").GetString();
        var jwksJson=await http.GetStringAsync(JwksEndpoint,cancellationToken);using var jwks=JsonDocument.Parse(jwksJson);var key=jwks.RootElement.GetProperty("keys").EnumerateArray().FirstOrDefault(x=>x.GetProperty("kid").GetString()==kid);if(key.ValueKind==JsonValueKind.Undefined)throw new InvalidOperationException("Google identity signing key was not found.");
        using var rsa=RSA.Create();rsa.ImportParameters(new RSAParameters{Modulus=Base64UrlDecode(key.GetProperty("n").GetString()!),Exponent=Base64UrlDecode(key.GetProperty("e").GetString()!)});if(!rsa.VerifyData(Encoding.ASCII.GetBytes(parts[0]+"."+parts[1]),Base64UrlDecode(parts[2]),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))throw new InvalidOperationException("Google identity signature validation failed.");
        var claims=payload.RootElement;var issuer=claims.GetProperty("iss").GetString();if(issuer is not "https://accounts.google.com" and not "accounts.google.com")throw new InvalidOperationException("Google identity issuer validation failed.");if(claims.GetProperty("aud").GetString()!=clientId)throw new InvalidOperationException("Google identity audience validation failed.");if(claims.GetProperty("exp").GetInt64()<=DateTimeOffset.UtcNow.ToUnixTimeSeconds())throw new InvalidOperationException("Google identity token has expired.");if(!claims.TryGetProperty("nonce",out var nonceClaim)||nonceClaim.GetString()!=nonce)throw new InvalidOperationException("Google identity nonce validation failed.");if(!claims.TryGetProperty("email_verified",out var verified)||!verified.GetBoolean())throw new InvalidOperationException("Google has not verified this email address.");
        return new VerifiedGoogleIdentity(claims.GetProperty("sub").GetString()!,claims.GetProperty("email").GetString()!,claims.TryGetProperty("name",out var name)?name.GetString()??claims.GetProperty("email").GetString()!:claims.GetProperty("email").GetString()!);
    }

    private static int FreePort(){var tcp=new System.Net.Sockets.TcpListener(IPAddress.Loopback,0);tcp.Start();var port=((IPEndPoint)tcp.LocalEndpoint).Port;tcp.Stop();return port;}
    private static string Form(IReadOnlyDictionary<string,string> values)=>string.Join("&",values.Select(x=>$"{Uri.EscapeDataString(x.Key)}={Uri.EscapeDataString(x.Value)}"));
    private static Dictionary<string,string> ParseQuery(string? query)=>(query??"").TrimStart('?').Split('&',StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Split('=',2)).ToDictionary(x=>Uri.UnescapeDataString(x[0].Replace('+',' ')),x=>x.Length>1?Uri.UnescapeDataString(x[1].Replace('+',' ')):"");
    private static string Base64Url(byte[] value)=>Convert.ToBase64String(value).TrimEnd('=').Replace('+','-').Replace('/','_');
    private static byte[] Base64UrlDecode(string value){var padded=value.Replace('-','+').Replace('_','/');padded+=new string('=',(4-padded.Length%4)%4);return Convert.FromBase64String(padded);}
}
