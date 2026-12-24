using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using ModbusScan.BACnet.APDU;
using ModbusScan.BACnet.NPDU;
using ModbusScan.BACnet.Types;

namespace ModbusScan.BACnet.Services.Confirmed
{
    public class ConfirmedServices : IBacNetServiceList
    {
        private NLog.Logger _logger = NLog.LogManager.GetCurrentClassLogger();
        private Dictionary<int, ReadPropertyMultiple> _rpmPool;
        private Dictionary<int, WriteProperty> _writePropertyPool;

        public ConfirmedServices()
        {
            _rpmPool = new Dictionary<int, ReadPropertyMultiple>();
            _writePropertyPool = new Dictionary<int, WriteProperty>();
        }

        public ArrayList ReadProperty(UInt16 destinationAddress, BacNetObject bacNetObject, BacNetEnums.BACNET_PROPERTY_ID propertyId)
        {
            var apdu = new ReadProperty(bacNetObject, propertyId);
            var npdu = new BacNetIpNpdu();
            npdu.ExpectingReply = true;
            BacNetRemoteDevice remote = null;
            foreach (BacNetRemoteDevice remoteDevice in BacNetDevice.Instance.Remote)
                if (remoteDevice.InstanceNumber == destinationAddress)
                    remote = remoteDevice;
            if (remote != null)
            {
                npdu.Destination = remote.BacAddress;
                BacNetDevice.Instance.Services.Execute(npdu, apdu, remote.EndPoint);
            BacNetDevice.Instance.Waiter = apdu.InvokeId;
                return WaitForResponce(apdu.InvokeId) as ArrayList;
            }
            return null;
        }

        public BacNetProperty ReadProperty(string address, BacNetEnums.BACNET_PROPERTY_ID propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_PRESENT_VALUE)
        {
            return ReadProperty(address, propId, 1000);
        }

        public BacNetProperty ReadProperty(string address, BacNetEnums.BACNET_PROPERTY_ID propId, int timeOut)
        {
            string[] addrArray = (address ?? "").Split('.');
            if (addrArray.Length != 2)
                throw new ArgumentException("BACnet adresi DeviceId.ObjectType:Instance biçiminde olmalı.", "address");

            uint deviceId;
            if (!uint.TryParse(addrArray[0], out deviceId))
                throw new ArgumentException("BACnet Device ID geçersiz.", "address");

            BacNetRemoteDevice remote = BacNetDevice.Instance.SearchRemote(BacNetRemoteDevice.Get(addrArray[0]));
            if (remote == null)
                throw new InvalidOperationException("BACnet cihazı keşfedilemedi: " + addrArray[0]);

            BacNetObject tmpObj = new BacNetObject(addrArray[1]);
            BacNetObject obj = remote.Objects.FirstOrDefault(s =>
                s.ObjectId == tmpObj.ObjectId && s.ObjectType == tmpObj.ObjectType);
            if (obj == null)
            {
                remote.Objects.Add(tmpObj);
                obj = tmpObj;
            }

            var apdu = new ReadProperty(obj, propId);
            var npdu = new BacNetIpNpdu { ExpectingReply = true, Destination = remote.BacAddress };
            BacNetDevice.Instance.Waiter = apdu.InvokeId;
            BacNetDevice.Instance.Services.Execute(npdu, apdu, remote.EndPoint);

            ArrayList valueList = WaitForResponce(apdu.InvokeId, timeOut) as ArrayList;
            if (valueList == null)
                throw new InvalidOperationException("BACnet ReadProperty yanıtı geçersiz.");
            if (valueList.Count == 1 && valueList[0] is BacNetEnums.BACNET_ERROR_CODE)
                throw new InvalidOperationException("BACnet hata kodu: " + valueList[0].ToString());

            BacNetProperty property = obj.Properties.FirstOrDefault(s => s.PropertyId.Value == (uint)propId);
            if (property == null)
            {
                property = new BacNetProperty { PropertyId = new BacNetUInt { Value = (uint)propId }, Values = valueList };
                obj.Properties.Add(property);
            }
            else
                property.Values = valueList;

            return property;
        }

        public bool? SubscribeCOV(string address, BacNetEnums.BACNET_PROPERTY_ID propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_PRESENT_VALUE)
        {
            string[] addrArray = address.Split('.');
            if (addrArray.Length != 2)
            {
                _logger.Warn("Wrong address: " + address);
                return null;
            }

            BacNetRemoteDevice remote = BacNetDevice.Instance.SearchRemote(BacNetRemoteDevice.Get(addrArray[0]));
            if (remote == null)
            {
                _logger.Warn("No such device in network. Device number: " + addrArray[0]);
                return null;
            }

            BacNetObject tmpObj;
            try
            {
                tmpObj = new BacNetObject(addrArray[1]);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex.Message);
                return null;
            }

            BacNetObject obj = remote.Objects.FirstOrDefault(s => s.ObjectId == tmpObj.ObjectId && s.ObjectType == tmpObj.ObjectType);
            if (obj == null)
            {
                remote.Objects.Add(tmpObj);
                obj = tmpObj;
            }
            var apdu = new SubscribeCOV(obj) { ProccessId = new BacNetUInt(5556) };
            var npdu = new BacNetIpNpdu { ExpectingReply = true, Destination = remote.BacAddress };

            BacNetDevice.Instance.Waiter = apdu.InvokeId;
            BacNetDevice.Instance.Services.Execute(npdu, apdu, remote.EndPoint);
            ArrayList valueList = WaitForResponce(apdu.InvokeId) as ArrayList;

            /*BacNetProperty property = obj.Properties.FirstOrDefault(s => s.PropertyId.Value == (uint)propId);
            if (property != null)
                property.Values = valueList ?? new ArrayList();
            else
            {
                property = new BacNetProperty { PropertyId = new BacNetUInt { Value = (uint)propId }, Values = valueList ?? new ArrayList() };
                obj.Properties.Add(property);
            }
            return property;*/
            return true;
        }

        public List<BacNetObject> Rpm(uint instanceId, List<BacNetObject> objectList)
        {
            BacNetRemoteDevice remote = BacNetDevice.Instance.SearchRemote(BacNetRemoteDevice.Get(instanceId.ToString()));
            if (remote == null)
            {
                return new List<BacNetObject>();
            }          

            var apdu = new ReadPropertyMultiple(objectList);
            var npdu = new BacNetIpNpdu { ExpectingReply = true, Destination = remote.BacAddress };

            BacNetDevice.Instance.Waiter = apdu.InvokeId;
            BacNetDevice.Instance.Services.Execute(npdu, apdu, remote.EndPoint);            
            objectList = WaitForResponce(apdu.InvokeId) as List<BacNetObject>;
            return objectList ?? new List<BacNetObject>();
        }

        public delegate void RpmEDelegate(uint deviceId, List<BacNetObject> objects);
        public void RpmE(uint instanceId, List<BacNetObject> objectList, RpmEDelegate callBack)
        {
            BacNetRemoteDevice remote = BacNetDevice.Instance.SearchRemote(BacNetRemoteDevice.Get(instanceId.ToString()));
            if (remote == null)
            {
                return;
            }

            var apdu = new ReadPropertyMultiple(objectList);
            apdu.CallBack = callBack;
            apdu.InstanceId = instanceId;
            var npdu = new BacNetIpNpdu { ExpectingReply = true, Destination = remote.BacAddress };

            lock (_rpmPool)
            {
                if (_rpmPool.ContainsKey(apdu.InvokeId))
                {
                    _rpmPool[apdu.InvokeId].CallBack(_rpmPool[apdu.InvokeId].InstanceId, null);
                    _rpmPool.Remove(apdu.InvokeId);
                }
                _rpmPool.Add(apdu.InvokeId, apdu);
            }
            
            BacNetDevice.Instance.Services.Execute(npdu, apdu, remote.EndPoint);
        }

        public void RpmCallBack(int invokeID, List<BacNetObject> objects)
        {
            lock (_rpmPool)
            {
                if (_rpmPool.ContainsKey(invokeID))
                {
                    _rpmPool[invokeID].CallBack(_rpmPool[invokeID].InstanceId, objects);
                    _rpmPool.Remove(invokeID);
                }
            }
        }

        public delegate void WritePropertyDelegate(uint deviceId, BacNetObject objectId, string status);
        public void WriteProperty(uint instanceId, BacNetObject bacNetObject, BacNetEnums.BACNET_PROPERTY_ID propertyId, ArrayList valueList, WritePropertyDelegate callBack = null)
        {
            SendWriteProperty(instanceId, bacNetObject, propertyId, valueList, callBack);
        }

        public string WritePropertySync(uint instanceId, BacNetObject bacNetObject,
            BacNetEnums.BACNET_PROPERTY_ID propertyId, ArrayList valueList, int timeoutMs)
        {
            if (timeoutMs < 100) timeoutMs = 2000;
            using (ManualResetEvent completed = new ManualResetEvent(false))
            {
                string status = null;
                int invokeId = SendWriteProperty(instanceId, bacNetObject, propertyId, valueList,
                    delegate(uint id, BacNetObject obj, string result)
                    {
                        status = result;
                        completed.Set();
                    });

                if (!completed.WaitOne(timeoutMs))
                {
                    lock (_writePropertyPool)
                        _writePropertyPool.Remove(invokeId);
                    throw new TimeoutException("BACnet WriteProperty yanıtı " + timeoutMs + " ms içinde gelmedi.");
                }

                if (!String.Equals(status, "Ok", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("BACnet WriteProperty reddedildi: " + (status ?? "Bilinmeyen yanıt"));
                return status;
            }
        }

        private int SendWriteProperty(uint instanceId, BacNetObject bacNetObject,
            BacNetEnums.BACNET_PROPERTY_ID propertyId, ArrayList valueList, WritePropertyDelegate callBack)
        {
            var apdu = new WriteProperty(bacNetObject, propertyId, valueList);
            apdu.InstanceId = instanceId;
            apdu.CallBack = callBack;
            var npdu = new BacNetIpNpdu { ExpectingReply = true };
            IPEndPoint endPoint = null;

            lock (BacNetDevice.Instance.Remote)
            {
                BacNetRemoteDevice remote = BacNetDevice.Instance.Remote.FirstOrDefault(d => d.InstanceNumber == instanceId);
                if (remote != null)
                {
                    npdu.Destination = remote.BacAddress;
                    endPoint = remote.EndPoint;
                }
            }
            if (endPoint == null)
                throw new InvalidOperationException("BACnet cihazı keşfedilemedi; yazma isteği gönderilmedi.");

            lock (_writePropertyPool)
            {
                if (_writePropertyPool.ContainsKey(apdu.InvokeId))
                {
                    WriteProperty previous = _writePropertyPool[apdu.InvokeId];
                    _writePropertyPool.Remove(apdu.InvokeId);
                    if (previous.CallBack != null)
                        previous.CallBack(previous.InstanceId, previous.ObjectId, "Invoke ID yeniden kullanıldı.");
                }
                _writePropertyPool.Add(apdu.InvokeId, apdu);
            }

            try
            {
                BacNetDevice.Instance.Services.Execute(npdu, apdu, endPoint);
            }
            catch
            {
                lock (_writePropertyPool) _writePropertyPool.Remove(apdu.InvokeId);
                throw;
            }
            return apdu.InvokeId;
        }

        public void WritePropertyCallBack(int invokeID, string status)
        {
            WriteProperty pending = null;
            lock (_writePropertyPool)
            {
                if (_writePropertyPool.ContainsKey(invokeID))
                {
                    pending = _writePropertyPool[invokeID];
                    _writePropertyPool.Remove(invokeID);
                }
            }
            if (pending != null && pending.CallBack != null)
                pending.CallBack(pending.InstanceId, pending.ObjectId, status);
        }

        public object WaitForResponce(int invokeId, int timeOut = 1000)
        {
            if (timeOut < 1) timeOut = 1000;
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeOut);
            while (true)
            {
                object current = BacNetDevice.Instance.Waiter;
                if (!(current is int))
                    return current;
                if (Convert.ToInt32(current) != invokeId)
                    return current;
                if (DateTime.UtcNow >= deadline)
                {
                    if (Object.Equals(BacNetDevice.Instance.Waiter, invokeId))
                        BacNetDevice.Instance.Waiter = null;
                    throw new TimeoutException("BACnet yanıtı " + timeOut + " ms içinde gelmedi.");
                }
                Thread.Sleep(5);
            }
        }

        public BacNetObject CreateObject(uint instanceId, BacNetObject bacNetObject) 
        {
            var npdu = new BacNetIpNpdu();
            var apdu = new CreateObject(bacNetObject);
            IPEndPoint endPoint = null;

            foreach (BacNetRemoteDevice remoteDevice in BacNetDevice.Instance.Remote)
            {
                if (remoteDevice.InstanceNumber == instanceId)
                {
                    npdu.Destination = remoteDevice.BacAddress;
                    endPoint = remoteDevice.EndPoint;
                    break;
                }
            }

            BacNetDevice.Instance.Services.Execute(npdu, apdu, endPoint);

            return apdu.NewObject;
        }

        public void DeletObject(uint instanceId, uint objectId) 
        {
            foreach (BacNetRemoteDevice remoteDivice in BacNetDevice.Instance.Remote) 
            {
                if (remoteDivice.InstanceNumber == instanceId) 
                {
                    foreach (var bacNetObject in remoteDivice.Objects) 
                    {
                        if (bacNetObject.ObjectId == objectId) 
                        {
                            var npdu = new BacNetIpNpdu();
                            npdu.Destination = remoteDivice.BacAddress;

                            var apdu = new DeleteObject(bacNetObject);

                            BacNetDevice.Instance.Services.Execute(npdu, apdu, remoteDivice.EndPoint);

                            return;
                        }
                    }
                }
            }
        }
      
    }
}
