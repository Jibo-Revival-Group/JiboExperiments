namespace Jibo.Cloud.Application.Services;
public sealed class RuntimeAccessSession(IRuntimeAccessClient client,RuntimePairingCredentialEvidence credential,byte[] session,string operation,
 Func<CancellationToken,Task<bool>> authority,TimeProvider? timeProvider=null)
{
 private readonly TimeProvider clock=timeProvider??TimeProvider.System;
 private readonly byte[] binding=session.ToArray();private readonly SemaphoreSlim gate=new(1,1);
 private sealed record Grant(DateTimeOffset Until,long Started,TimeSpan Duration);
 private Grant? grant;private int failed;
 public bool HasCurrentGrant => Volatile.Read(ref grant) is {} current &&
  current.Until > clock.GetUtcNow() && clock.GetElapsedTime(current.Started) < current.Duration &&
  Volatile.Read(ref failed) == 0;
 public async Task<bool> CheckAsync(CancellationToken cancellation)
 {
  cancellation.ThrowIfCancellationRequested();if(Volatile.Read(ref failed)!=0)return false;
  using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellation);deadline.CancelAfter(TimeSpan.FromSeconds(6));
  var acquired=false;
  try
  {
   await gate.WaitAsync(deadline.Token);acquired=true;if(HasCurrentGrant)return true;
   if(!client.IsReady||binding.Length!=32||!await authority(deadline.Token).WaitAsync(TimeSpan.FromSeconds(2),deadline.Token))return Fail();
   var requestStarted=clock.GetTimestamp();var requestedAt=clock.GetUtcNow();
   var expires=await client.AuthorizeAsync(credential,binding,operation,deadline.Token).WaitAsync(TimeSpan.FromSeconds(2),deadline.Token);
   if(expires is null||expires<=clock.GetUtcNow()||expires>clock.GetUtcNow().AddSeconds(5)||!await authority(deadline.Token).WaitAsync(TimeSpan.FromSeconds(2),deadline.Token))return Fail();
   deadline.Token.ThrowIfCancellationRequested();
   var until=expires.Value<requestedAt.AddSeconds(5)?expires.Value:requestedAt.AddSeconds(5);
   Volatile.Write(ref grant,new Grant(until,requestStarted,until-requestedAt));
   return HasCurrentGrant||Fail();
  }
  catch(OperationCanceledException)when(cancellation.IsCancellationRequested){throw;}
  catch(Exception){deadline.Cancel();return Fail();}
  finally{if(acquired)gate.Release();}
 }
 private bool Fail(){Interlocked.Exchange(ref failed,1);return false;}
}
