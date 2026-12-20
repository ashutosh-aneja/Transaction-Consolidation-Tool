[stripe-1797708733260.csv](https://github.com/user-attachments/files/36616493/stripe-1797708733260.csv)[razorpay-1797708778799.csv](https://github.com/user-attachments/files/36616489/razorpay-1797708778799.csv)Set DB Connection String, and create new database with name TransactionConsolidationDb then execute the sql scripts present in Database folder.
Run the application

Samples CSV Reports:
[UploadinPayment ID,Created At,Amount,Currency,Notes
pay_2001,12/03/2026,320.00,USD,Annual license renewal
pay_2002,12/15/2026,125.75,EUR,Consulting retainer
pay_2003,12/19/2026,75.00,US Dollar,Workshop ticket
pay_2004,12/28/2026,60.00,Euro,Support add-ong razorpay-1797708778799.csv…]()

[Uploadiid,created,amount,currency,description
ch_1001,2026-12-05T10:15:00Z,150.00,USD,Pro plan subscription
ch_1002,2026-12-12T14:30:00Z,89.50,Euro,API overage charge
ch_1003,2026-12-19T18:45:00Z,210.00,USD,Enterprise seat add-on
ch_1004,2026-12-22T08:00:00Z,45.25,€,Starter packng stripe-1797708733260.csv…]()


Use Swagger or postman

1. Upload Api: To upload CSV based reports from diferent providers(as of now supported stripe, razorpay)
<img width="1106" height="882" alt="image" src="https://github.com/user-attachments/assets/c024b159-7a5b-45c5-9892-ee9a67457eba" />

2. View monthly Summary api, give the year and month to check the summary reports
<img width="1141" height="881" alt="image" src="https://github.com/user-attachments/assets/1cc3d8a3-7e65-4ee7-a5e2-f08d839d1fd9" />
